using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Rhino.DocObjects.Custom;
using Rhino.FileIO;
using Rhino.PlugIns;

[assembly: Guid("ed923aa8-899c-4e72-a707-6a75995f197b")]

// Custom Rhino UserData requires a RhinoCommon plug-in identity. The fixture
// registers one in the isolated host process; it does not install a package.
public sealed class FixtureUserDataPlugin : PlugIn { }

internal static class FixtureUserData
{
    internal static void Register()
    {
        // A standalone Rhino.Inside test process does not necessarily run the
        // normal RhinoCommon plug-in loader. Its public bootstrap registers the
        // built-in UserDictionary serializers as well as callback dispatch.
        Rhino.Runtime.HostUtils.InitializeRhinoCommon();
        var assembly = typeof(FixtureUserDataPlugin).Assembly;
        var create = typeof(PlugIn).GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("Rhino.PlugIns.PlugIn.Create");
        var plugin = create.Invoke(null, new object?[] { typeof(FixtureUserDataPlugin), "Panel+ UserData fixture", "1.0", false, assembly }) as PlugIn
            ?? throw new InvalidOperationException("Rhino could not create the isolated UserData fixture plugin.");
        // The ordinary Rhino loader adds the created plugin to this process-local list.
        if (PlugIn.Find(assembly) == null)
            ((ICollection<PlugIn>)typeof(PlugIn).GetField("m_plugins", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Add(plugin);
        if (PlugIn.Find(assembly) == null)
            throw new InvalidOperationException("Rhino did not register the isolated UserData fixture plugin.");
    }
}

// Runs Hook when Rhino copies it, as third-party metadata can.
[Guid("8ac6c41f-2bd7-4d13-b2bb-309efda3a5ef")]
public sealed class HookedUserData : UserData
{
    internal static Action? Hook;
    internal static int Hooked;
    // Rhino tracks custom metadata until the geometry that owns it is deleted.
    internal static int Live => ((ICollection)typeof(UserData).GetField("g_attached_custom_user_datas", BindingFlags.Static | BindingFlags.NonPublic)!
        .GetValue(null)!).Count;
    public override string Description => "Fixture metadata with a copy callback";
    public override bool ShouldWrite => true;
    protected override bool Write(BinaryArchiveWriter archive) { archive.WriteInt(1); return true; }
    protected override bool Read(BinaryArchiveReader archive) => archive.ReadInt() == 1;
    protected override void OnDuplicate(UserData source)
    {
        var hook = Hook; Hook = null;
        if (hook == null) return;
        Hooked++;
        hook();
    }
}

// Counts and rejects every callback. Capture must not trigger any.
[Guid("a4d14983-2857-4c67-bd5b-2e7797edda87")]
public sealed class HostileUserData : UserData
{
    internal static int Calls;
    private static Exception Called() { Calls++; return new InvalidOperationException("Unexpected UserData callback"); }
    public override string Description => "Fixture metadata that rejects callbacks";
    public override bool ShouldWrite => throw Called();
    protected override bool Write(BinaryArchiveWriter archive) => throw Called();
    protected override bool Read(BinaryArchiveReader archive) => throw Called();
    protected override void OnDuplicate(UserData source) => throw Called();
}
