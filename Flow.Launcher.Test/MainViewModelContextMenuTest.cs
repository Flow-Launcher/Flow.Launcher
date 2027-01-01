﻿using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Flow.Launcher.Plugin;
using Flow.Launcher.Storage;
using Flow.Launcher.ViewModel;
using NUnit.Framework;

namespace Flow.Launcher.Test;

[TestFixture]
public class MainViewModelContextMenuTest
{
    [Test]
    public void ShouldShowClearSortData_WhenResultHasSelectedCount_ReturnsTrue()
    {
        var record = new UserSelectedRecord();
        var result = CreateResult("Chrome", "Browser", "ch");
        record.Add(result);
        var viewModel = CreateViewModel(record);

        Assert.That(viewModel.ShouldShowClearSortData(result), Is.True);
    }

    [Test]
    public void ShouldShowClearSortData_WhenResultHasNoSelectedCount_ReturnsFalse()
    {
        var record = new UserSelectedRecord();
        var result = CreateResult("Chrome", "Browser", "ch");
        var viewModel = CreateViewModel(record);

        Assert.That(viewModel.ShouldShowClearSortData(result), Is.False);
    }

    [Test]
    public void ShouldShowClearSortData_WhenAddSelectedCountIsFalse_ReturnsFalse()
    {
        var record = new UserSelectedRecord();
        var result = CreateResult("2+2", "4", "2+2", addSelectedCount: false);
        record.Add(result);
        var viewModel = CreateViewModel(record);

        Assert.That(viewModel.ShouldShowClearSortData(result), Is.False);
    }

    [Test]
    public void ShouldShowClearSortData_WhenResultIsNull_ReturnsFalse()
    {
        var record = new UserSelectedRecord();
        var viewModel = CreateViewModel(record);

        Assert.That(viewModel.ShouldShowClearSortData(null), Is.False);
    }

    [Test]
    public void ShouldShowClearSortData_WhenLegacyRecordsExist_ReturnsTrue()
    {
        var record = JsonSerializer.Deserialize<UserSelectedRecord>(
            """{"recordsWithQuery":{},"records":{"legacy-item":4}}""");
        var result = CreateResult("Legacy", "Item", "leg");
        result.RecordKey = "legacy-item";
        var viewModel = CreateViewModel(record);

        Assert.That(viewModel.ShouldShowClearSortData(result), Is.True);
    }

    private static MainViewModel CreateViewModel(UserSelectedRecord record)
    {
        var viewModel = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
        typeof(MainViewModel)
            .GetField("_userSelectedRecord", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(viewModel, record);
        return viewModel;
    }

    private static Result CreateResult(string title, string subTitle, string search, bool addSelectedCount = true)
    {
        return new Result
        {
            Title = title,
            SubTitle = subTitle,
            AddSelectedCount = addSelectedCount,
            OriginQuery = new Query
            {
                ActionKeyword = string.Empty,
                Search = search
            }
        };
    }
}
