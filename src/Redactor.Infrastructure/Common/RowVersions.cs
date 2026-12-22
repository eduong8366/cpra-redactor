namespace Redactor.Infrastructure.Common;

/// <summary>SQL Server rowversion tokens, sent to clients as Base64.</summary>
internal static class RowVersions
{
    public static string Encode(byte[] rowVersion) => Convert.ToBase64String(rowVersion);

    /// <summary>False for a missing token or one that is not 8 bytes of Base64.</summary>
    public static bool TryDecode(string? value, out byte[] rowVersion)
    {
        rowVersion = [];
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var buffer = new byte[8];
        if (!Convert.TryFromBase64String(value, buffer, out var written) || written != 8)
        {
            return false;
        }

        rowVersion = buffer;
        return true;
    }
}
