using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace BuildCleaner.Core.Security;

public static class SecretVault
{
    public static string ProtectString(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
        {
            return string.Empty;
        }

        byte[] raw = Encoding.UTF8.GetBytes(plainText);
        if (OperatingSystem.IsWindows())
        {
            byte[] protectedBytes = ProtectedData.Protect(raw, optionalEntropy: null, DataProtectionScope.CurrentUser);
            return "dpapi:" + Convert.ToBase64String(protectedBytes);
        }

        return "plain:" + Convert.ToBase64String(raw);
    }

    public static string UnprotectString(string? cipherText)
    {
        if (string.IsNullOrWhiteSpace(cipherText))
        {
            return string.Empty;
        }

        try
        {
            if (cipherText.StartsWith("dpapi:", StringComparison.Ordinal))
            {
                if (!OperatingSystem.IsWindows())
                {
                    return string.Empty;
                }
                byte[] encoded = Convert.FromBase64String(cipherText["dpapi:".Length..]);
                byte[] plain = ProtectedData.Unprotect(encoded, optionalEntropy: null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain);
            }

            if (cipherText.StartsWith("plain:", StringComparison.Ordinal))
            {
                byte[] encoded = Convert.FromBase64String(cipherText["plain:".Length..]);
                return Encoding.UTF8.GetString(encoded);
            }
        }
        catch
        {
            return string.Empty;
        }

        return string.Empty;
    }

    public static string RedactSecrets(string message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return string.Empty;
        }

        // Redact bearer tokens, PATs, or query token parameters
        string redacted = System.Text.RegularExpressions.Regex.Replace(
            message,
            @"(?i)(bearer\s+|token=|api[_-]?key=)([^\s&""']+)|\bgh[pousr]_[A-Za-z0-9_]+\b",
            match => match.Groups[1].Success
                ? match.Groups[1].Value + "***"
                : "***");
        return redacted;
    }

    public static bool IsWindows() => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
}
