namespace Redactor.Detection.Rules;

/// <summary>Check-digit and validity tests for numbers that have them.</summary>
public static class Checksums
{
    /// <summary>The Luhn (mod 10) check used by payment card numbers. Non-digits are ignored.</summary>
    public static bool Luhn(ReadOnlySpan<char> number)
    {
        var sum = 0;
        var digits = 0;
        var doubleIt = false;
        for (var i = number.Length - 1; i >= 0; i--)
        {
            if (!char.IsAsciiDigit(number[i]))
            {
                continue;
            }

            var d = number[i] - '0';
            if (doubleIt)
            {
                d *= 2;
                if (d > 9)
                {
                    d -= 9;
                }
            }

            sum += d;
            digits++;
            doubleIt = !doubleIt;
        }

        return digits > 1 && sum % 10 == 0;
    }

    /// <summary>
    /// The ABA routing number check: 3×(d1+d4+d7) + 7×(d2+d5+d8) + (d3+d6+d9) is a multiple of 10. The first
    /// two digits must also be a valid Federal Reserve prefix (00–12, 21–32, 61–72, 80).
    /// </summary>
    public static bool AbaRouting(ReadOnlySpan<char> number)
    {
        if (number.Length != 9)
        {
            return false;
        }

        Span<int> d = stackalloc int[9];
        for (var i = 0; i < 9; i++)
        {
            if (!char.IsAsciiDigit(number[i]))
            {
                return false;
            }

            d[i] = number[i] - '0';
        }

        var prefix = (d[0] * 10) + d[1];
        var validPrefix = prefix is (>= 0 and <= 12) or (>= 21 and <= 32) or (>= 61 and <= 72) or 80;
        var sum = (3 * (d[0] + d[3] + d[6])) + (7 * (d[1] + d[4] + d[7])) + d[2] + d[5] + d[8];
        return validPrefix && sum % 10 == 0 && !number.SequenceEqual("000000000");
    }

    /// <summary>
    /// Whether the parts of a Social Security number could have been issued: area 001–899 except 666,
    /// group 01–99, serial 0001–9999.
    /// </summary>
    public static bool SsnParts(int area, int group, int serial) =>
        area is >= 1 and <= 899 && area != 666 && group is >= 1 and <= 99 && serial is >= 1 and <= 9999;
}
