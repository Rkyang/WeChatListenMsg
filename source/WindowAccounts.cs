using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

internal static class WindowAccounts
{
    private static readonly string Property = "listenMsg.Account." + TokenFor(
        Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).ToUpperInvariant()).ToString("X");

    internal static string Get(IntPtr window, IEnumerable<string> accountIds)
    {
        IntPtr marker = Native.GetProp(window, Property);
        if (marker == IntPtr.Zero) return string.Empty;
        string account = string.Empty;
        foreach (string id in accountIds)
        {
            if (TokenFor(id) != marker) continue;
            if (account.Length != 0) return string.Empty;
            account = id;
        }
        return account;
    }

    internal static bool Set(IntPtr window, string account)
    {
        return Native.SetProp(window, Property, TokenFor(account));
    }

    internal static void Clear(IntPtr window)
    {
        Native.RemoveProp(window, Property);
    }

    // SetProp belongs to the WeChat window. The marker survives a listenMsg restart
    // while the same window is alive and disappears when WeChat destroys the window.
    private static IntPtr TokenFor(string value)
    {
        using (var hash = SHA256.Create())
        {
            long token = BitConverter.ToInt64(hash.ComputeHash(Encoding.UTF8.GetBytes(value)), 0) & long.MaxValue;
            return new IntPtr(token == 0 ? 1 : token);
        }
    }
}
