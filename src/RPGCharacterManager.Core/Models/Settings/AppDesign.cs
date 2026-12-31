namespace RPGCharacterManager.Core.Models.Settings;

/// <summary>
/// Дизайн интерфейса: собственные цвета, шрифт заголовков, скругления и рисунок фона.
///
/// Хранится отдельно от <see cref="ThemeMode"/>: прежние версии приложения не знают
/// этого параметра и пропускают его, а незнакомое значение режима оформления
/// заставило бы их сбросить весь файл настроек.
/// </summary>
public enum AppDesign
{
    /// <summary>Спокойное оформление без рисунка: цвета задаёт <see cref="ThemeMode"/>.</summary>
    Standard = 0,

    /// <summary>Лава.</summary>
    Lava = 1,

    /// <summary>Таверна.</summary>
    Tavern = 2,

    /// <summary>Лес эльфов.</summary>
    ElvenForest = 3,

    /// <summary>Ледяная крепость.</summary>
    IceFortress = 4,

    /// <summary>Подземелье.</summary>
    Dungeon = 5,

    /// <summary>Старый пергамент.</summary>
    OldParchment = 6,

    /// <summary>Некромант.</summary>
    Necromancer = 7,

    /// <summary>Звёздная магия.</summary>
    StarMagic = 8,
}
