using System.Text.RegularExpressions;

namespace RPGCharacterManager.Infrastructure.Diagnostics;

// Только разрешённые поля. Нельзя добавлять сюда исходные сообщения, формулы,
// имена, пути, стеки исключений, контакты или содержимое настроек.
internal sealed record DiagnosticSample(
    string Kind, int Mode = 0, int Sides = 0, int Face = 0, bool Selected = false,
    string Component = "", int Code = 0, string Severity = "", string Fault = "", long Count = 1);

internal sealed record DiagnosticBatch(
    string BatchId, string InstallationId, string Version, string Platform, string Day,
    List<DiagnosticSample> Samples)
{
    public string Type { get; } = "diagnostics";
    public int Schema { get; } = 1;
}

internal sealed record QueuedDiagnostics(DiagnosticBatch Payload, bool Attempted = false);
internal sealed record DiagnosticsOutbox(string InstallationId, List<QueuedDiagnostics> Batches);

internal static partial class DiagnosticsValidation
{
    internal static bool IsId(string? value) =>
        Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty;

    internal static bool IsComponent(string? value) =>
        value is not null && value.StartsWith("RPGCharacterManager.", StringComparison.Ordinal) && ComponentPattern().IsMatch(value);

    internal static bool IsValid(DiagnosticBatch batch) =>
        IsId(batch.BatchId) && IsId(batch.InstallationId)
        && batch.Version is not null && VersionPattern().IsMatch(batch.Version)
        && batch.Platform is "Windows-x64" or "Windows-x86" or "Windows-arm64" or "Other"
        && DateOnly.TryParseExact(batch.Day, "yyyy-MM-dd", out _)
        && batch.Samples is { Count: > 0 and <= 128 }
        && batch.Samples.All(IsValidSample);

    internal static bool IsValidSample(DiagnosticSample item)
    {
        if (item is null || item.Count is < 1 or > 1000000) return false;
        if (item.Kind == "dice") return item.Mode is >= 0 and <= 2
            && item.Sides is >= 2 and <= 1000000 && item.Face >= 1 && item.Face <= item.Sides
            && item.Component == "" && item.Code == 0 && item.Severity == "" && item.Fault == "";
        if (item.Kind == "error") return IsComponent(item.Component)
            && item.Severity is "Warning" or "Error" or "Critical"
            && item.Fault is "none" or "io" or "access" or "network" or "timeout" or "argument" or "cancelled" or "state" or "other"
            && item.Mode == 0 && item.Sides == 0 && item.Face == 0 && !item.Selected;
        return item.Kind is "session" or "roll" or "dropped"
            && item.Mode == 0 && item.Sides == 0 && item.Face == 0 && !item.Selected
            && item.Component == "" && item.Code == 0 && item.Severity == "" && item.Fault == "";
    }

    [GeneratedRegex(@"^[A-Za-z0-9_.+]{1,140}$", RegexOptions.CultureInvariant)]
    private static partial Regex ComponentPattern();

    [GeneratedRegex(@"^\d{1,4}\.\d{1,4}\.\d{1,4}$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
