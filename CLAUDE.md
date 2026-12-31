# RPG Character Manager

Настольное приложение для Windows: .NET 8, Avalonia, MVVM (CommunityToolkit.Mvvm), EF Core + SQLite.
Общаться с пользователем, писать комментарии в коде и тексты интерфейса — по-русски.

# Экономия контекста

- Сначала ищи grep'ом, потом читай только нужный диапазон строк (offset/limit).
- Большие файлы и логи целиком не читай.
- Вывод команд обрезай: head, tail, фильтр по нужным строкам.
- Не перечитывай то, что уже прочитано в этой сессии.

# Рабочая папка

- Работаем здесь, в `D:\Aboba\RPGCharacterManager-Work`. Оригинал `D:\Aboba\RPGCharacterManager` не трогать.
- `origin` — тот же репозиторий, что у оригинала. Коммит и push только по просьбе пользователя.
- Результаты сборки лежат вне папки: `%LOCALAPPDATA%\RPGCharacterManager\artifacts` (см. `Directory.Build.props`).
  Этот каталог общий с оригиналом: не собирать обе копии одновременно.

# Команды

- Сборка, тесты, запуск: `.\build.ps1 Build`, `.\build.ps1 Test`, `.\build.ps1 Run`. Скрипт закрывает запущенное приложение.
- Часть тестов: `dotnet test tests/RPGCharacterManager.Tests/RPGCharacterManager.Tests.csproj --filter "FullyQualifiedName~Dice" -v q --nologo`, вывод через `tail`: предупреждений сборки много.
- Для проверки вручную запускать с `--data-directory` и отдельным каталогом, чтобы не трогать настоящие данные.
- Окно проверять скрыто через скилл `ghost-test`: `test <exe> --actions steps.json --out <папка> -- --data-directory <папка>`.

# Где что лежит

- Главное окно и вкладки: `src/RPGCharacterManager.UI/Views/MainWindow.axaml`, `ViewModels/MainWindowViewModel.cs`, `Services/NavigationService.cs`.
- Разделы приложения (плитки новой вкладки): `src/RPGCharacterManager.UI/Shell/*ShellContributor.cs`, страница плиток `ViewModels/Documents/NewTabViewModel.cs`. Новый раздел добавляется вкладом подсистемы, а не в главном окне.
- Чтение базы из моделей представления: только в фоне, `Task.Run` или `Services/LatestRequest.cs` (Р-110). SQLite читает синхронно и иначе замораживает окно.
- Нейросетей в приложении нет по решению пользователя: не добавлять.
- Оформление: `src/RPGCharacterManager.UI/Themes/`, `Services/ThemeService.cs`. Цвета брать через `DynamicResource`.
- Дизайны: палитры `Themes/DesignPalettes.cs`, фон `Controls/DesignBackdrop.cs`, движение и сценки `Controls/DesignMotion*.cs`, выбор `ViewModels/Documents/ThemeOption.cs`.
- Броски: `src/RPGCharacterManager.Dice/DiceService.cs`, генератор `src/RPGCharacterManager.Engine/SystemRandomSource.cs`.
- Физика кубиков: `src/RPGCharacterManager.UI/DiceScene/`; свойства каждого вида (вес, отскок, трение) — `DieMaterial.cs`.
- Показ кубиков: `src/RPGCharacterManager.UI/Controls/DiceTray.cs`, формы `src/RPGCharacterManager.Core/Models/Dice/DieMesh.cs`.
- Причины архитектурных решений: `docs/ARCHITECTURE_DECISIONS.md` (искать по заголовкам `## Р-NN`).
- Не читать `src/RPGCharacterManager.Database/Migrations/*.Designer.cs`: это сгенерированные файлы по 4–5 тысяч строк.
