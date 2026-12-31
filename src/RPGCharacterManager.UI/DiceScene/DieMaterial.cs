using RPGCharacterManager.Core.Models.Dice;

namespace RPGCharacterManager.UI.DiceScene;

/// <summary>
/// Физические свойства вида кубика.
///
/// Масса и инерция здесь не задаются: их даёт форма тела. Поэтому монета кувыркается
/// вокруг своего ребра, а бочонок катится вдоль стола без особых правил для них.
/// Единица длины — радиус обычного кубика.
/// </summary>
/// <param name="Size">Радиус тела.</param>
/// <param name="Density">Плотность: тяжёлый кубик расталкивает лёгкие.</param>
/// <param name="Bounce">Упругость: доля скорости, остающаяся после удара.</param>
/// <param name="Friction">Трение о стол.</param>
/// <param name="Rolling">Сопротивление качению: чем больше, тем раньше кубик остановится.</param>
/// <param name="Speed">Скорость, с которой кубик бросают вдоль стола.</param>
/// <param name="Toss">Скорость, с которой его подбрасывают.</param>
/// <param name="Spin">Скорость вращения при броске, радиан в секунду.</param>
public sealed record DieMaterial(
    float Size, float Density, float Bounce, float Friction, float Rolling, float Speed, float Toss, float Spin)
{
    // Монета: тяжёлая, её подбрасывают, и она долго переворачивается в воздухе.
    private static readonly DieMaterial Coin = new(0.88f, 2.2f, 0.30f, 0.34f, 0.9f, 7.5f, 9.0f, 19);

    // Бочонок: катится боком, как карандаш.
    private static readonly DieMaterial Barrel = new(1.00f, 1.0f, 0.30f, 0.46f, 0.8f, 9.0f, 2.0f, 11);

    // Тетраэдр: почти не катится — втыкается ребром и быстро замирает.
    private static readonly DieMaterial Tetrahedron = new(1.12f, 1.0f, 0.16f, 0.62f, 1.6f, 10.0f, 3.0f, 13);

    // Куб: обычная игральная кость, скачет по рёбрам.
    private static readonly DieMaterial Cube = new(1.00f, 1.0f, 0.36f, 0.42f, 0.7f, 10.5f, 2.0f, 14);

    // Октаэдр: лёгкий и прыгучий.
    private static readonly DieMaterial Octahedron = new(1.00f, 0.9f, 0.44f, 0.38f, 0.7f, 10.0f, 2.5f, 15);

    // Трапецоэдр: скользкий волчок, переваливается вокруг острых вершин.
    private static readonly DieMaterial Trapezohedron = new(1.02f, 0.95f, 0.34f, 0.27f, 0.6f, 10.0f, 2.0f, 18);

    // Додекаэдр: катится заметно дальше куба.
    private static readonly DieMaterial Dodecahedron = new(1.00f, 1.1f, 0.38f, 0.36f, 0.45f, 11.0f, 1.5f, 13);

    // Икосаэдр: почти шар, катится долго и звонко отскакивает от бортиков.
    private static readonly DieMaterial Icosahedron = new(1.05f, 1.1f, 0.42f, 0.32f, 0.35f, 11.5f, 1.5f, 13);

    // Шар: самый тяжёлый, почти не подпрыгивает и катится, расталкивая остальных.
    private static readonly DieMaterial Ball = new(1.00f, 1.9f, 0.20f, 0.30f, 1.5f, 11.0f, 0.5f, 9);

    /// <summary>Возвращает свойства кубика указанной формы.</summary>
    /// <param name="shape">Форма кубика.</param>
    /// <returns>Физические свойства.</returns>
    public static DieMaterial For(DieShape shape) => shape switch
    {
        DieShape.Coin => Coin,
        DieShape.Barrel => Barrel,
        DieShape.Tetrahedron => Tetrahedron,
        DieShape.Octahedron => Octahedron,
        DieShape.Trapezohedron => Trapezohedron,
        DieShape.Dodecahedron => Dodecahedron,
        DieShape.Icosahedron => Icosahedron,
        DieShape.Ball => Ball,
        _ => Cube,
    };
}
