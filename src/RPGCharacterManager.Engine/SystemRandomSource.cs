using System.Buffers.Binary;
using System.Security.Cryptography;
using RPGCharacterManager.Core.Abstractions.Engine;

namespace RPGCharacterManager.Engine;

/// <summary>
/// Равномерные случайные значения из криптографического генератора операционной системы.
/// Каждое значение независимо от истории бросков: единицы, максимумы и их серии
/// не подавляются и не компенсируются. Обе границы диапазона включены.
/// </summary>
public sealed class SystemRandomSource : IRandomSource
{
    /// <inheritdoc />
    public int Next(int minimumInclusive, int maximumInclusive)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumInclusive, minimumInclusive);

        if (minimumInclusive == maximumInclusive)
        {
            return minimumInclusive;
        }

        if (maximumInclusive < int.MaxValue)
        {
            // GetInt32 исключает верхнюю границу и устраняет смещение, которое
            // возникло бы при простом делении случайного числа по модулю числа граней.
            return RandomNumberGenerator.GetInt32(minimumInclusive, maximumInclusive + 1);
        }

        if (minimumInclusive > int.MinValue)
        {
            // При включённом int.MaxValue нельзя вычислять maximum + 1.
            // Сдвигаем диапазон на единицу вниз, а затем возвращаем её результату.
            return RandomNumberGenerator.GetInt32(minimumInclusive - 1, maximumInclusive) + 1;
        }

        // Полный диапазон Int32: все 2^32 битовых комбинации равновероятны.
        Span<byte> bytes = stackalloc byte[sizeof(int)];
        RandomNumberGenerator.Fill(bytes);
        return BinaryPrimitives.ReadInt32LittleEndian(bytes);
    }
}
