/** Private opt-in diagnostics store. Never expose rows, identifiers or sheet URLs via doGet/doPost. */
const DIAGNOSTIC_HEADERS = ['Получено UTC', 'Диагностический код', 'Версия', 'Платформа', 'Пакет',
  'День события UTC', 'Вид', 'Режим', 'Граней', 'Выпало', 'Выбрано', 'Компонент', 'Код ошибки',
  'Уровень', 'Тип сбоя', 'Количество'];
const DIAGNOSTIC_ROW_LIMIT = 100000;

function validDiagnosticId_(value) {
  return typeof value === 'string' && /^[0-9a-f]{32}$/.test(value) && !/^0+$/.test(value);
}

function exactKeys_(value, allowed) {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
    && Object.keys(value).every(key => allowed.includes(key));
}

function validDiagnosticSample_(s) {
  if (!exactKeys_(s, ['kind', 'mode', 'sides', 'face', 'selected', 'component', 'code', 'severity', 'fault', 'count'])) return false;
  if (!Number.isSafeInteger(s.count) || s.count < 1 || s.count > 1000000) return false;
  if (!Number.isInteger(s.mode) || !Number.isInteger(s.sides) || !Number.isInteger(s.face)
    || !Number.isInteger(s.code) || s.code < -2147483648 || s.code > 2147483647 || typeof s.selected !== 'boolean') return false;
  if (s.kind === 'dice') return s.mode >= 0 && s.mode <= 2 && s.sides >= 2 && s.sides <= 1000000
    && s.face >= 1 && s.face <= s.sides && s.component === '' && s.code === 0 && s.severity === '' && s.fault === '';
  if (s.kind === 'error') return typeof s.component === 'string' && /^RPGCharacterManager\.[A-Za-z0-9_.+]{1,120}$/.test(s.component)
    && ['Warning', 'Error', 'Critical'].includes(s.severity)
    && ['none', 'io', 'access', 'network', 'timeout', 'argument', 'cancelled', 'state', 'other'].includes(s.fault)
    && s.mode === 0 && s.sides === 0 && s.face === 0 && !s.selected;
  return ['session', 'roll', 'dropped'].includes(s.kind) && s.mode === 0 && s.sides === 0 && s.face === 0
    && !s.selected && s.component === '' && s.code === 0 && s.severity === '' && s.fault === '';
}

function validateDiagnosticBatch_(d, now) {
  if (!exactKeys_(d, ['type', 'schema', 'batchId', 'installationId', 'version', 'platform', 'day', 'samples'])) return false;
  if (d.type !== 'diagnostics' || d.schema !== 1 || !validDiagnosticId_(d.batchId) || !validDiagnosticId_(d.installationId)) return false;
  if (typeof d.version !== 'string' || !/^\d{1,4}\.\d{1,4}\.\d{1,4}$/.test(d.version)) return false;
  if (!['Windows-x64', 'Windows-x86', 'Windows-arm64', 'Other'].includes(d.platform)) return false;
  if (typeof d.day !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(d.day)) return false;
  const date = new Date(d.day + 'T00:00:00.000Z');
  if (!Number.isFinite(date.getTime()) || date.toISOString().slice(0, 10) !== d.day) return false;
  const today = new Date(now.toISOString().slice(0, 10) + 'T00:00:00.000Z');
  if (date < new Date(today.getTime() - 30 * 86400000) || date > new Date(today.getTime() + 86400000)) return false;
  return Array.isArray(d.samples) && d.samples.length > 0 && d.samples.length <= 128 && d.samples.every(validDiagnosticSample_);
}

function diagnosticRows_(d, now) {
  const prefix = [now.toISOString().slice(0, 10), d.installationId, d.version, d.platform, d.batchId, d.day];
  const rows = [[...prefix, 'batch', 0, 0, 0, false, '', 0, '', '', 1]];
  for (const s of d.samples)
    rows.push([...prefix, s.kind, s.mode, s.sides, s.face, s.selected, s.component, s.code, s.severity, s.fault, s.count]);
  return rows;
}

function diagnosticsSheet_() {
  const id = PropertiesService.getScriptProperties().getProperty('DIAGNOSTICS_SPREADSHEET_ID');
  if (!id) throw new Error('diagnostics_not_configured');
  const sheet = SpreadsheetApp.openById(id).getSheetByName('Данные');
  if (!sheet || JSON.stringify(sheet.getRange(1, 1, 1, 16).getValues()[0]) !== JSON.stringify(DIAGNOSTIC_HEADERS))
    throw new Error('diagnostics_schema_mismatch');
  return sheet;
}

function acceptDiagnostics_(data) {
  const now = new Date();
  if (!validateDiagnosticBatch_(data, now)) return json_({ ok: false, error: 'invalid_request' });
  const lock = LockService.getScriptLock();
  if (!lock.tryLock(10000)) return json_({ ok: false, error: 'busy' });
  try {
    const sheet = diagnosticsSheet_();
    const last = sheet.getLastRow();
    if (last > 1) {
      const found = sheet.getRange(2, 5, last - 1, 1).createTextFinder(data.batchId).matchEntireCell(true).findNext();
      if (found) return json_({ ok: sheet.getRange(found.getRow(), 2).getValue() === data.installationId,
        batchId: data.batchId });
    }
    const properties = PropertiesService.getScriptProperties();
    const day = now.toISOString().slice(0, 10);
    const daily = properties.getProperty('DIAGNOSTICS_RATE_DAY') === day
      ? Number(properties.getProperty('DIAGNOSTICS_RATE_COUNT') || 0) : 0;
    const cache = CacheService.getScriptCache();
    const rateKey = 'diagnostics:' + data.installationId + ':' + now.toISOString().slice(0, 13);
    const hourly = Number(cache.get(rateKey) || 0);
    if (daily >= 2000 || hourly >= 120) return json_({ ok: false, error: 'rate_limited' });
    const rows = diagnosticRows_(data, now);
    if (last + rows.length > DIAGNOSTIC_ROW_LIMIT + 1) return json_({ ok: false, error: 'capacity' });
    if (sheet.getMaxRows() < last + rows.length) sheet.insertRowsAfter(sheet.getMaxRows(), last + rows.length - sheet.getMaxRows());
    // Одна запись диапазона содержит и маркер batch, и все счётчики. После
    // потери ответа повтор найдёт batchId: отдельного неатомарного счётчика нет.
    sheet.getRange(last + 1, 1, rows.length, 6).setNumberFormat('@');
    sheet.getRange(last + 1, 1, rows.length, 16).setValues(rows);
    SpreadsheetApp.flush();
    properties.setProperties({ DIAGNOSTICS_RATE_DAY: day, DIAGNOSTICS_RATE_COUNT: String(daily + 1) });
    cache.put(rateKey, String(hourly + 1), 3600);
    return json_({ ok: true, batchId: data.batchId });
  } catch (error) {
    console.error('diagnostics_store_failed');
    return json_({ ok: false, error: 'server_error' });
  } finally { lock.releaseLock(); }
}

/** Run once by the owner after configuring DIAGNOSTICS_SPREADSHEET_ID; not exposed by the web endpoint. */
function initializeDiagnostics() {
  diagnosticsSheet_();
  refreshDiagnosticsReport_();
  const existing = ScriptApp.getProjectTriggers().some(trigger => trigger.getHandlerFunction() === 'purgeOldDiagnostics');
  if (!existing) ScriptApp.newTrigger('purgeOldDiagnostics').timeBased().everyDays(1).atHour(3).create();
  purgeOldDiagnostics();
}

/** Keeps the imported report's managed formula ranges aligned with the bounded data store. */
function refreshDiagnosticsReport_() {
  const sheet = diagnosticsSheet_();
  if (sheet.getMaxRows() < DIAGNOSTIC_ROW_LIMIT + 1)
    sheet.insertRowsAfter(sheet.getMaxRows(), DIAGNOSTIC_ROW_LIMIT + 1 - sheet.getMaxRows());
  const book = sheet.getParent();
  const overview = book.getSheetByName('Обзор');
  const dice = book.getSheetByName('d20');
  // Only the generated report's formula cells are managed here; filters stay untouched.
  for (const [tab, range] of [[overview, 'B2:B5'], [dice, 'B8:B27']]) {
    if (!tab) continue;
    const block = tab.getRange(range);
    const formulas = block.getFormulas();
    block.setFormulas(formulas.map(row => row.map(formula =>
      formula.replace(/:\$([A-Z]+)\$\d+/g, (_, column) => ':$' + column + '$' + (DIAGNOSTIC_ROW_LIMIT + 1)))));
  }
}

/** Retention is 30 days after receipt, including when the owner has sorted rows. */
function purgeOldDiagnostics() {
  const lock = LockService.getScriptLock();
  lock.waitLock(10000);
  try {
    const sheet = diagnosticsSheet_();
    if (sheet.getLastRow() <= 1) return;
    const cutoff = new Date(Date.now() - 30 * 86400000).toISOString().slice(0, 10);
    const days = sheet.getRange(2, 1, sheet.getLastRow() - 1, 1).getValues();
    let removed = false;
    for (let end = days.length - 1; end >= 0;) {
      if (String(days[end][0]) >= cutoff) { end--; continue; }
      let start = end;
      while (start > 0 && String(days[start - 1][0]) < cutoff) start--;
      sheet.deleteRows(start + 2, end - start + 1);
      removed = true;
      end = start - 1;
    }
    if (removed) refreshDiagnosticsReport_();
  } finally { lock.releaseLock(); }
}
