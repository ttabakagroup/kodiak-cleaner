using KodiakCleaner.Core.Tools;
using Microsoft.Win32;
using Xunit;

namespace KodiakCleaner.Core.Tests;

public class PrivacySwitchesTests
{
    [Fact]
    public void Switches_are_A_to_Z_with_unique_titles()
    {
        var titles = PrivacySwitches.All.Select(s => s.Title).ToList();
        Assert.Equal(titles.OrderBy(t => t, StringComparer.OrdinalIgnoreCase), titles);
        Assert.Equal(titles.Count, titles.Distinct().Count());
    }

    [Fact]
    public void Every_value_differs_from_its_default_and_ends_in_a_sentence()
    {
        foreach (var sw in PrivacySwitches.All)
        {
            Assert.EndsWith(".", sw.What);
            foreach (var v in sw.Values)
            {
                Assert.True(v.Default is null || !PrivacyValue.Same(v.Private, v.Default), $"{sw.Title} {v.Name}");
                Assert.True(v.Hive is RegistryHive.CurrentUser or RegistryHive.LocalMachine);
            }
        }
    }

    [Fact]
    public void Admin_only_when_a_value_is_machine_wide()
    {
        Assert.True(PrivacySwitches.All.Single(s => s.Title == "Send Only Required Diagnostic Data").NeedsAdmin);
        Assert.False(PrivacySwitches.All.Single(s => s.Title == "Stop Ads Based on Your Activity").NeedsAdmin);
    }

    [Fact]
    public void IsOn_needs_every_value_private()
    {
        var sw = PrivacySwitches.All.Single(s => s.Title == "Hide Suggestions in Start");
        Assert.True(sw.IsOn(v => 0));
        Assert.False(sw.IsOn(v => v.Name == "SystemPaneSuggestionsEnabled" ? 1 : 0));
        Assert.False(sw.IsOn(v => null));
        var loc = PrivacySwitches.All.Single(s => s.Title.Contains("Location"));
        Assert.True(loc.IsOn(v => "deny"));
    }

    [Fact]
    public void Off_deletes_values_Windows_doesnt_have()
    {
        var sw = PrivacySwitches.All.Single(s => s.Title == "Never Ask for Feedback");
        Assert.Equal(0, PrivacySwitches.Changes(sw, true).Single().Data);
        Assert.Null(PrivacySwitches.Changes(sw, false).Single().Data);
    }

    [Fact]
    public void Backup_restores_old_values_and_removes_new_ones()
    {
        var sw = PrivacySwitches.All.Single(s => s.Title == "Keep Web Results Out of Start Search");
        var text = PrivacySwitches.Backup(sw.Values, v => v.Name == "BingSearchEnabled" ? 1 : null);
        Assert.StartsWith("Windows Registry Editor Version 5.00", text);
        Assert.Contains(@"[HKEY_CURRENT_USER\Software\Policies\Microsoft\Windows\Explorer]", text);
        Assert.Contains("\"DisableSearchBoxSuggestions\"=-", text);
        Assert.Contains("\"BingSearchEnabled\"=dword:00000001", text);
        var loc = PrivacySwitches.All.Single(s => s.Title.Contains("Location"));
        Assert.Contains("\"Value\"=\"Allow\"", PrivacySwitches.Backup(loc.Values, v => "Allow"));
    }
}
