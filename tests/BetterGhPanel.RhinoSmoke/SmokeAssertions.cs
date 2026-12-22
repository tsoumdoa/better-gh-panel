using System;

internal static class SmokeAssertions
{
    internal static int Count { get; private set; }

    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        Count++;
        Console.WriteLine("PASS: " + message);
    }
}
