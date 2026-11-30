namespace Vietlott.Core;

/// <summary>
/// PRNG xoshiro256** (Blackman &amp; Vigna, 2018), khởi tạo trạng thái bằng SplitMix64 từ seed.
/// Cài đặt cố định trong dự án nên cùng seed luôn cho cùng dãy số trên mọi máy / phiên bản .NET.
/// </summary>
public struct Xoshiro256StarStar
{
    private ulong _s0, _s1, _s2, _s3;

    public Xoshiro256StarStar(long seed)
    {
        ulong sm = unchecked((ulong)seed);
        _s0 = SplitMix64(ref sm);
        _s1 = SplitMix64(ref sm);
        _s2 = SplitMix64(ref sm);
        _s3 = SplitMix64(ref sm);
    }

    /// <summary>Tạo trực tiếp từ trạng thái (dùng cho kiểm thử với vector chuẩn).</summary>
    public static Xoshiro256StarStar FromState(ulong s0, ulong s1, ulong s2, ulong s3)
    {
        var x = default(Xoshiro256StarStar);
        x._s0 = s0; x._s1 = s1; x._s2 = s2; x._s3 = s3;
        return x;
    }

    public static ulong SplitMix64(ref ulong state)
    {
        ulong z = unchecked(state += 0x9E3779B97F4A7C15UL);
        z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
        z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
        return z ^ (z >> 31);
    }

    private static ulong Rotl(ulong x, int k) => (x << k) | (x >> (64 - k));

    public ulong NextUInt64()
    {
        ulong result = unchecked(Rotl(_s1 * 5, 7) * 9);
        ulong t = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= t;
        _s3 = Rotl(_s3, 45);
        return result;
    }

    /// <summary>Số nguyên đều trong [0, bound) không lệch (Lemire, có loại bỏ).</summary>
    public uint NextBounded(uint bound)
    {
        ulong x = NextUInt64() >> 32;
        ulong m = x * bound;
        uint l = (uint)m;
        if (l < bound)
        {
            uint t = (uint)(-bound) % bound;
            while (l < t)
            {
                x = NextUInt64() >> 32;
                m = x * bound;
                l = (uint)m;
            }
        }
        return (uint)(m >> 32);
    }

    /// <summary>
    /// Sinh một vé theo quy tắc của game: lấy lần lượt từng số chính đều trong [1, Max], bỏ số trùng
    /// (rút không hoàn lại), sau đó (nếu có) số đặc biệt đều trong các số còn lại.
    /// Trả về khoá đã mã hoá (xem <see cref="GameDefinition.EncodeKey"/>).
    /// </summary>
    public ulong NextTicketKey(GameDefinition game)
    {
        ulong mask = 0;
        int count = 0;
        uint max = (uint)game.MaxNumber;
        while (count < game.MainCount)
        {
            ulong bit = 1UL << (int)(NextBounded(max) + 1);
            if ((mask & bit) != 0) continue;
            mask |= bit;
            count++;
        }
        if (!game.HasSpecial) return mask;
        while (true)
        {
            int s = (int)NextBounded(max) + 1;
            if ((mask & (1UL << s)) == 0) return mask | ((ulong)s << 56);
        }
    }
}
