using System;
using System.Collections.Generic;

internal sealed class WindowAccounts
{
    // Windows removes window properties when the window is destroyed, even if its handle is reused.
    private readonly string property = "listenMsg.Account." + Guid.NewGuid().ToString("N");
    private readonly Dictionary<IntPtr, Binding> bindings = new Dictionary<IntPtr, Binding>();
    private int sequence;

    private sealed class Binding
    {
        internal IntPtr Token;
        internal string Account;
    }

    internal string Get(IntPtr window)
    {
        Binding binding;
        return bindings.TryGetValue(window, out binding) && Native.GetProp(window, property) == binding.Token
            ? binding.Account : string.Empty;
    }

    internal bool Set(IntPtr window, string account)
    {
        var token = new IntPtr(++sequence);
        if (!Native.SetProp(window, property, token)) return false;
        bindings[window] = new Binding { Token = token, Account = account };
        return true;
    }

    internal void Clear(IntPtr window)
    {
        if (Get(window).Length > 0) Native.RemoveProp(window, property);
        bindings.Remove(window);
    }

    internal void Clear()
    {
        foreach (var item in bindings)
            if (Native.GetProp(item.Key, property) == item.Value.Token) Native.RemoveProp(item.Key, property);
        bindings.Clear();
    }
}
