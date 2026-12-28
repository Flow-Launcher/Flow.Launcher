using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Explorer;
using Flow.Launcher.Plugin.Explorer.Search;
using Flow.Launcher.Plugin.Explorer.Search.DirectoryInfo;
using Flow.Launcher.Plugin.Explorer.Search.QuickAccessLinks;
using Flow.Launcher.Plugin.Explorer.Search.WindowsIndex;
using Flow.Launcher.Plugin.SharedCommands;
using Flow.Launcher.Storage;
using Flow.Launcher.ViewModel;
using NUnit.Framework;
using NUnit.Framework.Legacy;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Versioning;
using static Flow.Launcher.Plugin.Explorer.Search.SearchManager;

namespace Flow.Launcher.Test.Plugins
{
    /// <summary>
    /// These tests require the use of CSearchManager class from Microsoft.Search.Interop.
    /// Windows Search service needs to be running to complete the tests
    /// </summary>
    [TestFixture]
    public class ExplorerTest
    {
        private bool PreviousLocationExistsReturnsTrue(string dummyString) => true;

        private bool PreviousLocationNotExistReturnsFalse(string dummyString) => false;

        [SupportedOSPlatform("windows7.0")]
        [TestCase("C:\\SomeFolder\\", "directory='file:C:\\SomeFolder\\'")]
        public void GivenWindowsIndexSearch_WhenProvidedFolderPath_ThenQueryWhereRestrictionsShouldUseDirectoryString(string path, string expectedString)
        {
            // When
            var folderPath = path;
            var result = QueryConstructor.TopLevelDirectoryConstraint(folderPath);

            // Then
            ClassicAssert.IsTrue(result == expectedString,
                $"Expected QueryWhereRestrictions string: {expectedString}{Environment.NewLine} " +
                $"Actual: {result}{Environment.NewLine}");
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("C:\\", $"SELECT TOP 100 System.FileName, System.ItemUrl, System.ItemType FROM SystemIndex WHERE directory='file:C:\\' ORDER BY {QueryConstructor.OrderIdentifier}")]
        [TestCase("C:\\SomeFolder\\", $"SELECT TOP 100 System.FileName, System.ItemUrl, System.ItemType FROM SystemIndex WHERE directory='file:C:\\SomeFolder\\' ORDER BY {QueryConstructor.OrderIdentifier}")]
        public void GivenWindowsIndexSearch_WhenSearchTypeIsTopLevelDirectorySearch_ThenQueryShouldUseExpectedString(string folderPath, string expectedString)
        {
            // Given
            var queryConstructor = new QueryConstructor(new Settings());

            //When            
            var queryString = queryConstructor.Directory(folderPath);

            // Then
            ClassicAssert.IsTrue(queryString.Replace("  ", " ") == expectedString.Replace("  ", " "),
                $"Expected string: {expectedString}{Environment.NewLine} " +
                $"Actual string was: {queryString}{Environment.NewLine}");
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("C:\\SomeFolder", "flow.launcher.sln", "SELECT TOP 100 System.FileName, System.ItemUrl, System.ItemType" +
                                                         " FROM SystemIndex WHERE directory='file:C:\\SomeFolder'" +
                                                         " AND (System.FileName LIKE 'flow.launcher.sln%' OR CONTAINS(System.FileName,'\"flow.launcher.sln*\"'))" +
                                                         $" ORDER BY {QueryConstructor.OrderIdentifier}")]
        public void GivenWindowsIndexSearchTopLevelDirectory_WhenSearchingForSpecificItem_ThenQueryShouldUseExpectedString(
            string folderPath, string userSearchString, string expectedString)
        {
            // Given
            var queryConstructor = new QueryConstructor(new Settings());

            //When            
            var queryString = queryConstructor.Directory(folderPath, userSearchString);

            // Then
            ClassicAssert.AreEqual(expectedString, queryString);
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("scope='file:'")]
        public void GivenWindowsIndexSearch_WhenSearchAllFoldersAndFiles_ThenQueryWhereRestrictionsShouldUseScopeString(string expectedString)
        {
            //When
            const string resultString = QueryConstructor.RestrictionsForAllFilesAndFoldersSearch;

            // Then
            ClassicAssert.AreEqual(expectedString, resultString);
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("flow.launcher.sln", "SELECT TOP 100 \"System.FileName\", \"System.ItemUrl\", \"System.ItemType\" " +
                                       "FROM \"SystemIndex\" WHERE (System.FileName LIKE 'flow.launcher.sln%' " +
                                       $"OR CONTAINS(System.FileName,'\"flow.launcher.sln*\"',1033)) AND scope='file:' ORDER BY {QueryConstructor.OrderIdentifier}")]
        [TestCase("", $"SELECT TOP 100 \"System.FileName\", \"System.ItemUrl\", \"System.ItemType\" FROM \"SystemIndex\" WHERE WorkId IS NOT NULL AND scope='file:' ORDER BY {QueryConstructor.OrderIdentifier}")]
        public void GivenWindowsIndexSearch_WhenSearchAllFoldersAndFiles_ThenQueryShouldUseExpectedString(
            string userSearchString, string expectedString)
        {
            // Given
            var queryConstructor = new QueryConstructor(new Settings());
            var baseQuery = queryConstructor.CreateBaseQuery();

            // The system running this test could have a different content locale than the hard-coded 1033 LCID en-US.
            var queryContentLocale = baseQuery.QueryContentLocale;
            expectedString = expectedString.Replace("1033", queryContentLocale.ToString(CultureInfo.InvariantCulture));

            // When
            var resultString = queryConstructor.FilesAndFolders(userSearchString);

            // Then
            ClassicAssert.AreEqual(expectedString, resultString);
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase(@"some words", @"FREETEXT('some words')")]
        public void GivenWindowsIndexSearch_WhenQueryWhereRestrictionsIsForFileContentSearch_ThenShouldReturnFreeTextString(
            string querySearchString, string expectedString)
        {
            // Given
            _ = new QueryConstructor(new Settings());

            //When
            var resultString = QueryConstructor.RestrictionsForFileContentSearch(querySearchString);

            // Then
            ClassicAssert.IsTrue(resultString == expectedString,
                $"Expected QueryWhereRestrictions string: {expectedString}{Environment.NewLine} " +
                $"Actual string was: {resultString}{Environment.NewLine}");
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("some words", "SELECT TOP 100 System.FileName, System.ItemUrl, System.ItemType " +
                                $"FROM SystemIndex WHERE FREETEXT('some words') AND scope='file:' ORDER BY {QueryConstructor.OrderIdentifier}")]
        public void GivenWindowsIndexSearch_WhenSearchForFileContent_ThenQueryShouldUseExpectedString(
            string userSearchString, string expectedString)
        {
            // Given
            var queryConstructor = new QueryConstructor(new Settings());

            //When
            var resultString = queryConstructor.FileContent(userSearchString);

            // Then
            ClassicAssert.IsTrue(resultString == expectedString,
                $"Expected query string: {expectedString}{Environment.NewLine} " +
                $"Actual string was: {resultString}{Environment.NewLine}");
        }

        public static void GivenQuery_WhenActionKeywordForFileContentSearchExists_ThenFileContentSearchRequiredShouldReturnTrue()
        {
            // Given
            var query = new Query
            {
                ActionKeyword = "doc:", Search = "search term"
            };

            var searchManager = new SearchManager(new Settings(), new PluginInitContext());

            // When
            var result = searchManager.IsFileContentSearch(query.ActionKeyword);

            // Then
            ClassicAssert.IsTrue(result,
                $"Expected True for file content search. {Environment.NewLine} " +
                $"Actual result was: {result}{Environment.NewLine}");
        }

        [TestCase(@"c:\\", false)]
        [TestCase(@"i:\", true)]
        [TestCase(@"\c:\", false)]
        [TestCase(@"cc:\", false)]
        [TestCase(@"\\\SomeNetworkLocation\", false)]
        [TestCase(@"\\SomeNetworkLocation\", true)]
        [TestCase("RandomFile", false)]
        [TestCase(@"c:\>*", true)]
        [TestCase(@"c:\>", true)]
        [TestCase(@"c:\SomeLocation\SomeOtherLocation\>", true)]
        [TestCase(@"c:\SomeLocation\SomeOtherLocation", true)]
        [TestCase(@"c:\SomeLocation\SomeOtherLocation\SomeFile.exe", true)]
        [TestCase(@"\\SomeNetworkLocation\SomeFile.exe", true)]

        public void WhenGivenQuerySearchString_ThenShouldIndicateIfIsLocationPathString(string querySearchString, bool expectedResult)
        {
            // When, Given
            var result = FilesFolders.IsLocationPathString(querySearchString);

            //Then
            ClassicAssert.IsTrue(result == expectedResult,
                $"Expected query search string check result is: {expectedResult} {Environment.NewLine} " +
                $"Actual check result is {result} {Environment.NewLine}");

        }

        [TestCase(@"C:\SomeFolder\SomeApp", true, @"C:\SomeFolder\")]
        [TestCase(@"C:\SomeFolder\SomeApp\SomeFile", true, @"C:\SomeFolder\SomeApp\")]
        [TestCase(@"C:\NonExistentFolder\SomeApp", false, "")]
        public void GivenAPartialPath_WhenPreviousLevelDirectoryExists_ThenShouldReturnThePreviousDirectoryPathString(
            string path, bool previousDirectoryExists, string expectedString)
        {
            // When
            Func<string, bool> previousLocationExists = null;
            if (previousDirectoryExists)
            {
                previousLocationExists = PreviousLocationExistsReturnsTrue;
            }
            else
            {
                previousLocationExists = PreviousLocationNotExistReturnsFalse;
            }

            // Given
            var previousDirectoryPath = FilesFolders.GetPreviousExistingDirectory(previousLocationExists, path);

            //Then
            ClassicAssert.IsTrue(previousDirectoryPath == expectedString,
                $"Expected path string: {expectedString} {Environment.NewLine} " +
                $"Actual path string is {previousDirectoryPath} {Environment.NewLine}");
        }

        [TestCase(@"C:\NonExistentFolder\SomeApp", @"C:\NonExistentFolder\")]
        [TestCase(@"C:\NonExistentFolder\SomeApp\", @"C:\NonExistentFolder\SomeApp\")]
        public void WhenGivenAPath_ThenShouldReturnThePreviousDirectoryPathIfIncompleteOrOriginalString(
            string path, string expectedString)
        {
            var returnedPath = FilesFolders.ReturnPreviousDirectoryIfIncompleteString(path);

            //Then
            ClassicAssert.IsTrue(returnedPath == expectedString,
                $"Expected path string: {expectedString} {Environment.NewLine} " +
                $"Actual path string is {returnedPath} {Environment.NewLine}");
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("c:\\SomeFolder", "scope='file:c:\\SomeFolder'")]
        [TestCase("c:\\OtherFolder", "scope='file:c:\\OtherFolder'")]
        public void GivenFilePath_WhenSearchPatternHotKeyIsSearchAll_ThenQueryWhereRestrictionsShouldUseScopeString(string path, string expectedString)
        {
            //When
            var resultString = QueryConstructor.RecursiveDirectoryConstraint(path);

            // Then
            ClassicAssert.AreEqual(expectedString, resultString);
        }

        [SupportedOSPlatform("windows7.0")]
        [TestCase("c:\\somefolder\\>somefile", "*somefile*")]
        [TestCase("c:\\somefolder\\somefile", "somefile*")]
        [TestCase("c:\\somefolder\\", "*")]
        public void GivenDirectoryInfoSearch_WhenSearchPatternHotKeyIsSearchAll_ThenSearchCriteriaShouldUseCriteriaString(string path, string expectedString)
        {

            //When
            var resultString = DirectoryInfoSearch.ConstructSearchCriteria(path);

            // Then
            ClassicAssert.AreEqual(expectedString, resultString);
        }

        [TestCase("c:\\somefolder\\someotherfolder", ResultType.Folder, "irrelevant", false, true, "c:\\somefolder\\someotherfolder\\")]
        [TestCase("c:\\somefolder\\someotherfolder\\", ResultType.Folder, "irrelevant", true, true, "c:\\somefolder\\someotherfolder\\")]
        [TestCase("c:\\somefolder\\someotherfolder", ResultType.Folder, "irrelevant", true, false, "p c:\\somefolder\\someotherfolder\\")]
        [TestCase("c:\\somefolder\\someotherfolder\\", ResultType.Folder, "irrelevant", false, false, "c:\\somefolder\\someotherfolder\\")]
        [TestCase("c:\\somefolder\\someotherfolder", ResultType.Folder, "p", true, false, "p c:\\somefolder\\someotherfolder\\")]
        [TestCase("c:\\somefolder\\someotherfolder", ResultType.Folder, "", true, true, "c:\\somefolder\\someotherfolder\\")]
        public void GivenFolderResult_WhenGetPath_ThenPathShouldBeExpectedString(
            string path, 
            ResultType type, 
            string actionKeyword,
            bool pathSearchKeywordEnabled, 
            bool searchActionKeywordEnabled,
            string expectedResult)
        {
            // Given
            var settings = new Settings() 
            {
                PathSearchKeywordEnabled = pathSearchKeywordEnabled,
                PathSearchActionKeyword = "p",
                SearchActionKeywordEnabled = searchActionKeywordEnabled,
                SearchActionKeyword = Query.GlobalPluginWildcardSign
            };
            ResultManager.Init(new PluginInitContext(), settings);
            
            // When
            var result = ResultManager.GetPathWithActionKeyword(path, type, actionKeyword);

            // Then
            ClassicAssert.AreEqual(result, expectedResult);
        }

        [TestCase("c:\\somefolder\\somefile", ResultType.File, "irrelevant", false, true, "e c:\\somefolder\\somefile")]
        [TestCase("c:\\somefolder\\somefile", ResultType.File, "p", true, false, "p c:\\somefolder\\somefile")]
        [TestCase("c:\\somefolder\\somefile", ResultType.File, "e", true, true, "e c:\\somefolder\\somefile")]
        [TestCase("c:\\somefolder\\somefile", ResultType.File, "irrelevant", false, false, "e c:\\somefolder\\somefile")]
        public void GivenFileResult_WhenGetPath_ThenPathShouldBeExpectedString(
            string path,
            ResultType type,
            string actionKeyword,
            bool pathSearchKeywordEnabled,
            bool searchActionKeywordEnabled,
            string expectedResult)
        {
            // Given
            var settings = new Settings()
            {
                PathSearchKeywordEnabled = pathSearchKeywordEnabled,
                PathSearchActionKeyword = "p",
                SearchActionKeywordEnabled = searchActionKeywordEnabled,
                SearchActionKeyword = "e"
            };
            ResultManager.Init(new PluginInitContext(), settings);

            // When
            var result = ResultManager.GetPathWithActionKeyword(path, type, actionKeyword);

            // Then
            ClassicAssert.AreEqual(result, expectedResult);
        }

        [TestCase("somefolder", "c:\\somefolder\\", ResultType.Folder, "q", false, false, "q somefolder")]
        [TestCase("somefolder", "c:\\somefolder\\", ResultType.Folder, "i", true, false, "p c:\\somefolder\\")]
        [TestCase("somefolder", "c:\\somefolder\\", ResultType.Folder, "irrelevant", true, true, "c:\\somefolder\\")]
        public void GivenQueryWithFolderTypeResult_WhenGetAutoComplete_ThenResultShouldBeExpectedString(
            string title,
            string path,
            ResultType resultType,
            string actionKeyword,
            bool pathSearchKeywordEnabled,
            bool searchActionKeywordEnabled,
            string expectedResult)
        {
            // Given
            var query = new Query() { ActionKeyword = actionKeyword };
            var settings = new Settings()
            {
                PathSearchKeywordEnabled = pathSearchKeywordEnabled,
                PathSearchActionKeyword = "p",
                SearchActionKeywordEnabled = searchActionKeywordEnabled,
                SearchActionKeyword = Query.GlobalPluginWildcardSign,
                QuickAccessActionKeyword = "q",
                IndexSearchActionKeyword = "i"
            };
            ResultManager.Init(new PluginInitContext(), settings);

            // When
            var result = ResultManager.GetAutoCompleteText(title, query, path, resultType);

            // Then
            ClassicAssert.AreEqual(result, expectedResult);
        }

        [TestCase("somefile", "c:\\somefolder\\somefile", ResultType.File, "q", false, false, "q somefile")]
        [TestCase("somefile", "c:\\somefolder\\somefile", ResultType.File, "i", true, false, "p c:\\somefolder\\somefile")]
        [TestCase("somefile", "c:\\somefolder\\somefile", ResultType.File, "irrelevant", true, true, "c:\\somefolder\\somefile")]
        public void GivenQueryWithFileTypeResult_WhenGetAutoComplete_ThenResultShouldBeExpectedString(
            string title,
            string path,
            ResultType resultType,
            string actionKeyword,
            bool pathSearchKeywordEnabled,
            bool searchActionKeywordEnabled,
            string expectedResult)
        {
            // Given
            var query = new Query() { ActionKeyword = actionKeyword };
            var settings = new Settings()
            {
                QuickAccessActionKeyword = "q",
                IndexSearchActionKeyword = "i",
                PathSearchActionKeyword = "p",
                PathSearchKeywordEnabled = pathSearchKeywordEnabled,
                SearchActionKeywordEnabled = searchActionKeywordEnabled,
                SearchActionKeyword = Query.GlobalPluginWildcardSign
            };
            ResultManager.Init(new PluginInitContext(), settings);

            // When
            var result = ResultManager.GetAutoCompleteText(title, query, path, resultType);

            // Then
            ClassicAssert.AreEqual(result, expectedResult);
        }

        [Test]
        public void ResultPathDisplay_DefaultKeepsFullPath()
        {
            const string path = @"\\server\share\folder\subfolder\item";
            var result = FolderResult(path);

            ResultManager.ApplyPathDisplay([result], new Settings());

            Assert.That(result.SubTitle, Is.EqualTo(path));
            Assert.That(result.RecordKey, Is.Null);
        }

        [TestCase(@"\\server\share\folder\subfolder\item", @"subfolder\item")]
        [TestCase(@"\\SERVER\share\folder2\item", @"folder2\item")]
        [TestCase(@"\\server\share2\folder\item", @"\\server\share2\folder\item")]
        [TestCase(@"D:\Work\item", @"Work\item")]
        [TestCase(@"D:/Work/item", @"Work/item")]
        [TestCase(@"C:/other/item", @"C:/other/item")]
        [TestCase(@"C:\Documents\item", @"C:\Documents\item")]
        public void RelativePath_UsesMostSpecificQuickAccessDirectory(string path, string expected)
        {
            var settings = new Settings
            {
                ResultPathDisplay = Settings.PathDisplayMode.RelativeToQuickAccess,
                QuickAccessLinks =
                [
                    new AccessLink { Path = @"\\SERVER\share\folder\" },
                    new AccessLink { Path = @"\\server\share", Type = ResultType.Volume },
                    new AccessLink { Path = @"D:\", Type = ResultType.Volume },
                    new AccessLink { Path = @"C:\Documents", Type = ResultType.File }
                ]
            };
            var result = FolderResult(path);

            ResultManager.ApplyPathDisplay([result], settings);

            Assert.That(result.DisplaySubTitle, Is.EqualTo(expected));
        }

        [TestCase(@"\\server\share\folder\subfolder\item", @"…\subfolder\item")]
        [TestCase(@"\\server\share\folder\item", @"…\folder\item")]
        [TestCase(@"\\server\share\folder", @"\\server\share\folder")]
        [TestCase(@"\\server\share", @"\\server\share")]
        [TestCase(@"C:\", @"C:\")]
        [TestCase(@"C:\folder\item", @"C:\folder\item")]
        [TestCase(@"C:\folder\subfolder\item\", @"…\subfolder\item")]
        public void ShortenedPath_KeepsLastTwoFoldersWithoutSplittingRoots(string path, string expected)
        {
            var result = FolderResult(path);

            ResultManager.ApplyPathDisplay([result], new Settings { ResultPathDisplay = Settings.PathDisplayMode.Shortened });

            Assert.That(result.DisplaySubTitle, Is.EqualTo(expected));
        }

        [Test]
        public void PathDisplay_UsesOneModeForTheBatch()
        {
            var settings = new Settings { ResultPathDisplay = Settings.PathDisplayMode.Shortened };
            var first = FolderResult(@"C:\root\a\first");
            var second = FolderResult(@"C:\root\b\second");

            IEnumerable<Result> Results()
            {
                yield return first;
                settings.ResultPathDisplay = Settings.PathDisplayMode.Full;
                yield return second;
            }

            ResultManager.ApplyPathDisplay(Results(), settings);

            Assert.That(first.DisplaySubTitle, Is.EqualTo(@"…\a\first"));
            Assert.That(second.DisplaySubTitle, Is.EqualTo(@"…\b\second"));
        }

        [Test]
        public void PathDisplay_PreservesPinnedAndLastOpenedIdentity(
            [Values] Settings.PathDisplayMode savedMode,
            [Values] Settings.PathDisplayMode currentMode,
            [Values(ResultType.File, ResultType.Folder)] ResultType type)
        {
            Result Create(string server, Settings.PathDisplayMode mode)
            {
                var root = $@"\\{server}\share";
                var path = root + @"\folder\subfolder\item";
                var result = new Result
                {
                    Title = "item",
                    SubTitle = type == ResultType.File ? Path.GetDirectoryName(path) : path,
                    CopyText = path,
                    SubTitleToolTip = path,
                    ContextData = new SearchResult { Type = type, FullPath = path },
                    PluginID = "Explorer",
                    OriginQuery = new Query { TrimmedQuery = "item" }
                };
                ResultManager.ApplyPathDisplay([result], new Settings
                {
                    ResultPathDisplay = mode,
                    QuickAccessLinks = [new AccessLink { Path = root }]
                });
                return result;
            }

            var saved = Create("first", savedMode);
            var pin = new Record { Title = saved.Title, SubTitle = saved.SubTitle, PluginID = saved.PluginID };
            var history = new History();
            history.Add(saved);
            var current = Create("first", currentMode);
            var other = Create("second", currentMode);
            history.Add(current);
            history.Add(other);

            const string path = @"\\first\share\folder\subfolder\item";
            Assert.That(current.SubTitle, Is.EqualTo(type == ResultType.File ? Path.GetDirectoryName(path) : path));
            var view = new ResultViewModel(current.Clone(), null);
            var expectedDisplay = currentMode switch
            {
                Settings.PathDisplayMode.RelativeToQuickAccess => type == ResultType.File ? @"folder\subfolder" : @"folder\subfolder\item",
                Settings.PathDisplayMode.Shortened => type == ResultType.File ? @"…\folder\subfolder" : @"…\subfolder\item",
                _ => current.SubTitle
            };
            Assert.That(view.DisplaySubTitle, Is.EqualTo(expectedDisplay));
            Assert.That(view.PreviewDescription, Is.EqualTo(current.SubTitle));
            Assert.That(view.ShowSubTitleToolTip, Is.EqualTo(path));
            Assert.That(current.RecordKey, Is.Null);
            Assert.That(current.CopyText, Is.EqualTo(path));
            Assert.That(current.SubTitleToolTip, Is.EqualTo(path));
            Assert.That(pin.Equals(current), Is.True);
            Assert.That(pin.Equals(other), Is.False);
            Assert.That(history.LastOpenedHistoryItems, Has.Count.EqualTo(2));
            var original = history.LastOpenedHistoryItems[0];
            Assert.That(original.Equals(current), Is.True);
            Assert.That(original.Equals(other), Is.False);
            Assert.That(history.Remove(original, removeAllMatchingResults: true), Is.EqualTo(1));
            Assert.That(history.LastOpenedHistoryItems[0].Equals(other), Is.True);
        }

        private static Result FolderResult(string path) => new()
        {
            Title = Path.GetFileName(path),
            SubTitle = path,
            ContextData = new SearchResult { Type = ResultType.Folder, FullPath = path }
        };

        [TestCase(@"c:\foo", @"c:\foo", true)]
        [TestCase(@"C:\Foo\", @"c:\foo\", true)]
        [TestCase(@"c:\foo", @"c:\foo\", false)]
        public void GivenTwoPaths_WhenCompared_ThenShouldBeExpectedSameOrDifferent(string path1, string path2, bool expectedResult)
        {
            // Given
            var comparator = PathEqualityComparator.Instance;
            var result1 = new Result
            {
                Title = Path.GetFileName(path1),
                SubTitle = path1
            };
            var result2 = new Result
            {
                Title = Path.GetFileName(path2),
                SubTitle = path2
            };

            // When, Then
            ClassicAssert.AreEqual(expectedResult, comparator.Equals(result1, result2));
        }

        [TestCase(@"c:\foo\", @"c:\foo\")]
        [TestCase(@"C:\Foo\", @"c:\foo\")]
        public void GivenTwoPaths_WhenComparedHasCode_ThenShouldBeSame(string path1, string path2)
        {
            // Given
            var comparator = PathEqualityComparator.Instance;
            var result1 = new Result
            {
                Title = Path.GetFileName(path1),
                SubTitle = path1
            };
            var result2 = new Result
            {
                Title = Path.GetFileName(path2),
                SubTitle = path2
            };

            var hash1 = comparator.GetHashCode(result1);
            var hash2 = comparator.GetHashCode(result2);

            // When, Then
            ClassicAssert.IsTrue(hash1 == hash2);
        }

        [TestCase(@"%appdata%", true)]
        [TestCase(@"%appdata%\123", true)]
        [TestCase(@"c:\foo %appdata%\", false)]
        [TestCase(@"c:\users\%USERNAME%\downloads", true)]
        [TestCase(@"c:\downloads", false)]
        [TestCase(@"%", false)]
        [TestCase(@"%%", false)]
        [TestCase(@"%bla%blabla%", false)]
        public void GivenPath_WhenHavingEnvironmentVariableOrNot_ThenShouldBeExpected(string path, bool expectedResult)
        {
            // When
            var result = EnvironmentVariables.HasEnvironmentVar(path);

            // Then
            ClassicAssert.AreEqual(result, expectedResult);
        }

        [Test]
        public void GivenNonHomeFolderPaths_WhenCheckedWithIsHomeFolderPath_ThenShouldReturnFalse()
        {
            // Given
            var nonHomeFolders = new[]
            {
                @"C:\SomeRandomFolder",
                @"C:\Windows\System32",
                @"C:\Program Files",
            };

            // When, Then
            foreach (var folder in nonHomeFolders)
            {
                ClassicAssert.IsFalse(ResultManager.IsHomeFolderPath(folder),
                    $"Expected '{folder}' to NOT be recognized as a home folder");
            }
        }

        [Test]
        public void GivenPathsInsideHomeDirectories_WhenCheckedWithIsHomeFolderPath_ThenShouldReturnTrue()
{
            var desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            
            if (string.IsNullOrEmpty(desktopPath))
            {
                Assert.Ignore("Desktop special folder path is unavailable in this environment.");
            }

            var homeFolderVariants = new[]
            {
                Path.Combine(desktopPath, "dummy_desktop_file"),
                Path.Combine(desktopPath, "dummy_desktop_folder") + "\\\\",
                desktopPath + "\\\\dummy_desktop_folder\\\\",
                Path.Combine(desktopPath, "dummy_desktop_folder", "dummy_desktop_file"),
            };

            foreach (var path in homeFolderVariants)
            {
                ClassicAssert.IsTrue(ResultManager.IsHomeFolderPath(path),
                    $"Expected '{path}' to be recognized as inside a home folder");
            }
        }
    }
}
