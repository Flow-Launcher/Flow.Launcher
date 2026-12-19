using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Flow.Launcher.Plugin;
using Flow.Launcher.ViewModel;
using iNKORE.UI.WPF.Modern.Controls;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class SettingsLifetimeTests
{
    [Test]
    public void ActiveRowStillReceivesQueryTimeChanges()
    {
        var pair = new PluginPair { Metadata = new PluginMetadata() };
        var row = new PluginViewModel { PluginPair = pair };
        var changed = new List<string>();
        row.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

        Collect();
        pair.Metadata.AvgQueryTime = 42;

        Assert.That(changed, Does.Contain(nameof(PluginViewModel.QueryTime)));
        Assert.That(changed, Does.Contain(nameof(PluginViewModel.InitAndQueryTime)));
        GC.KeepAlive(row);
    }

    [Test]
    public void PluginMetadataDoesNotKeepDiscardedRowAlive()
    {
        var pair = new PluginPair { Metadata = new PluginMetadata() };
        var row = CreateRow(pair);

        Collect();

        Assert.That(row.IsAlive, Is.False);
        GC.KeepAlive(pair);
    }

    [Test]
    public void DiscardedSettingsControlsCanBeCollected()
    {
        // Initialize WPF pack resources even when this test runs alone.
        _ = System.Windows.Application.Current;
        var (card, infoBar) = CreateControls();

        Collect();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(card.IsAlive, Is.False, "SettingsCard");
            Assert.That(infoBar.IsAlive, Is.False, "InfoBar");
        }
    }

    // Keep the strong references outside the frame performing the collection.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateRow(PluginPair pair) =>
        new(new PluginViewModel { PluginPair = pair });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Card, WeakReference InfoBar) CreateControls() =>
        (new(new SettingsCard()), new(new InfoBar()));

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
