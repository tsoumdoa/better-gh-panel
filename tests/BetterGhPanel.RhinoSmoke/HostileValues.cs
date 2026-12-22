using System;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;

// Subclasses standing in for third-party values. The plugin must never call them.
internal sealed class HostileNumber : GH_Number
{
    internal static int Calls;
    private static Exception Called() { Calls++; return new InvalidOperationException("Unexpected call into a hostile number"); }
    public override double Value { get => throw Called(); set => throw Called(); }
    public override bool IsValid => throw Called();
    public override string IsValidWhyNot => throw Called();
    public override string TypeName => throw Called();
    public override string TypeDescription => throw Called();
    public override object ScriptVariable() => throw Called();
}

internal sealed class HostileCurve : GH_Curve
{
    internal static int Calls;
    private static Exception Called() { Calls++; return new InvalidOperationException("Unexpected call into a hostile curve"); }
    public override Curve Value { get => throw Called(); set => throw Called(); }
    public override bool IsValid => throw Called();
    public override string IsValidWhyNot => throw Called();
    public override string TypeName => throw Called();
    public override string TypeDescription => throw Called();
    public override object ScriptVariable() => throw Called();
}

internal sealed class HostileLineCurve : LineCurve
{
    internal static int Calls;
    public override bool IsValid { get { Calls++; throw new InvalidOperationException("Unexpected call into a hostile line curve"); } }
}
