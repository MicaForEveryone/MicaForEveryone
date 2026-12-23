// LICENSE NOTICE:
// This files incorporates material using MPL-2.0:
// https://github.com/files-community/Files/blob/8042c6e6e5bbe987c1a6829a3938c661635c3fc7/src/Files.App/Helpers/Application/AppMemoryHelper.cs
// and is therefore, licensed using MPL-2.0.
// The terms of MPL-2.0 can be found at:
// https://www.mozilla.org/en-US/MPL/2.0/

using System;
using static TerraFX.Interop.Windows.Windows;

namespace MicaForEveryone.App.Helpers;

internal static class GCHelper
{
    public static void Collect(bool gui)
    {
        if (gui)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
        }
        else
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        }

        K32EmptyWorkingSet(GetCurrentProcess());
    }
}
