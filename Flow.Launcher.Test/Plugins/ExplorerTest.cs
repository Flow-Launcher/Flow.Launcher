using Flow.Launcher.Plugin;
using Flow.Launcher.Plugin.Explorer;
using Flow.Launcher.Plugin.Explorer.Search;
using Flow.Launcher.Plugin.Explorer.Search.DirectoryInfo;
using Flow.Launcher.Plugin.Explorer.Search.WindowsIndex;
using Flow.Launcher.Plugin.Explorer.ViewModels;
using Flow.Launcher.Plugin.SharedCommands;
using Moq;
using NUnit.Framework;
using NUnit.Framework.Legacy;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using System.Windows;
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

        [TestCase(true, ResultType.File, "plugin_explorer_move_to_recycle_bin_subtitle")]
        [TestCase(false, ResultType.File, "plugin_explorer_deletefile_subtitle")]
        [TestCase(true, ResultType.Folder, "plugin_explorer_move_to_recycle_bin_subtitle")]
        [TestCase(false, ResultType.Folder, "plugin_explorer_deletefolder_subtitle")]
        public void ContextMenu_DeleteResult_UsesExpectedSubtitle(bool deleteToRecycleBin, ResultType resultType, string expectedKey)
        {
            var apiMock = new Mock<IPublicAPI>();
            apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);

            var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
            var settings = new Settings { DeleteToRecycleBin = deleteToRecycleBin };
            var menu = new ContextMenu(context, settings);

            var results = menu.LoadContextMenus(new Result
            {
                ContextData = new SearchResult { FullPath = @"C:\temp\item", Type = resultType }
            });

            var deleteResult = results.First(r => r.Title == "plugin_explorer_deletefilefolder");
            ClassicAssert.AreEqual(expectedKey, deleteResult.SubTitle);
        }

        [Test]
        public void ContextMenu_DeleteResult_WhenConfirmationCanceled_DoesNotDelete()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"fl_ctx_cancel_{Path.GetRandomFileName()}.txt");
            File.WriteAllText(tempFile, "cancel test");

            try
            {
                var apiMock = new Mock<IPublicAPI>();
                apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);
                apiMock.Setup(x => x.ShowMsgBox(It.IsAny<string>(), It.IsAny<string>(), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.OK))
                    .Returns(MessageBoxResult.Cancel);

                var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
                var settings = new Settings { DeleteToRecycleBin = true, ConfirmBeforeDeleting = true };
                var menu = new ContextMenu(context, settings);

                var deleteResult = menu.LoadContextMenus(new Result
                {
                    ContextData = new SearchResult { FullPath = tempFile, Type = ResultType.File }
                }).First(r => r.Title == "plugin_explorer_deletefilefolder");

                bool actionResult = deleteResult.Action(new ActionContext());

                ClassicAssert.IsFalse(actionResult);
                ClassicAssert.IsTrue(File.Exists(tempFile));
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }

        [Test]
        public void ContextMenu_DeleteResult_WhenConfirmBeforeDeletingIsFalse_SkipsPromptAndDeletes()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"fl_ctx_noprompt_{Path.GetRandomFileName()}.txt");
            File.WriteAllText(tempFile, "no prompt test");

            try
            {
                var apiMock = new Mock<IPublicAPI>();
                apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);

                var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
                var settings = new Settings { DeleteToRecycleBin = false, ConfirmBeforeDeleting = false };
                var menu = new ContextMenu(context, settings);

                var deleteResult = menu.LoadContextMenus(new Result
                {
                    ContextData = new SearchResult { FullPath = tempFile, Type = ResultType.File }
                }).First(r => r.Title == "plugin_explorer_deletefilefolder");

                bool actionResult = deleteResult.Action(new ActionContext());

                ClassicAssert.IsTrue(actionResult);
                ClassicAssert.IsFalse(File.Exists(tempFile));
                apiMock.Verify(x => x.ShowMsgBox(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageBoxButton>(), It.IsAny<MessageBoxImage>(), It.IsAny<MessageBoxResult>()), Times.Never);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
        }

        [Test]
        public async Task ContextMenu_DeleteResult_WhenRecycleBinEnabled_MovesToRecycleBinAsync()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), $"fl_ctx_recycle_{Path.GetRandomFileName()}.txt");
            File.WriteAllText(tempFile, "recycle test");
            bool cleanedUp = false;

            try
            {
                var showMsgTcs = new TaskCompletionSource<string>();
                var apiMock = new Mock<IPublicAPI>();
                apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);
                apiMock.Setup(x => x.ShowMsg(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                    .Callback<string, string, string>((title, _, _) => showMsgTcs.TrySetResult(title));

                var context = new PluginInitContext { API = apiMock.Object };
                Flow.Launcher.Plugin.Explorer.Main.Context = context;
                var settings = new Settings { DeleteToRecycleBin = true, ConfirmBeforeDeleting = false };
                var menu = new ContextMenu(context, settings);

                var deleteResult = menu.LoadContextMenus(new Result
                {
                    ContextData = new SearchResult { FullPath = tempFile, Type = ResultType.File }
                }).First(r => r.Title == "plugin_explorer_deletefilefolder");

                bool actionResult = deleteResult.Action(new ActionContext());

                ClassicAssert.IsTrue(actionResult);
                ClassicAssert.IsFalse(File.Exists(tempFile));
                cleanedUp = FilesFoldersTest.TryCleanupRecycledTestItem(tempFile);
                ClassicAssert.IsTrue(cleanedUp, "Expected file to exist in Recycle Bin.");
                apiMock.Verify(x => x.ShowMsgBox(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageBoxButton>(), It.IsAny<MessageBoxImage>(), It.IsAny<MessageBoxResult>()), Times.Never);
                var msgTitle = await showMsgTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
                ClassicAssert.AreEqual("plugin_explorer_move_to_recycle_bin_success", msgTitle);
            }
            finally
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
                if (!cleanedUp)
                    FilesFoldersTest.TryCleanupRecycledTestItem(tempFile);
            }
        }

        [Test]
        public void ContextMenu_DeleteResult_WhenRecycleBinNotSupportedAndUserCancels_ReturnsFalseWithoutError()
        {
            var apiMock = new Mock<IPublicAPI>();
            apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);
            apiMock.Setup(x => x.ShowMsgBox(
                    "plugin_explorer_move_to_recycle_bin_not_supported_confirm_permanent_delete",
                    "plugin_explorer_deletefilefolder",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning,
                    MessageBoxResult.OK))
                .Returns(MessageBoxResult.Cancel);

            var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
            var settings = new Settings
            {
                DeleteToRecycleBin = true,
                RecycleBinFallback = Settings.RecycleBinFallbackOption.Ask,
                ConfirmBeforeDeleting = false
            };
            var menu = new ContextMenu(context, settings);

            var deleteResult = menu.LoadContextMenus(new Result
            {
                ContextData = new SearchResult { FullPath = @"\\localhost\nonexistent_share\file.txt", Type = ResultType.File }
            }).First(r => r.Title == "plugin_explorer_deletefilefolder");

            bool actionResult = deleteResult.Action(new ActionContext());

            ClassicAssert.IsFalse(actionResult);
            apiMock.Verify(x => x.ShowMsgError(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        [Test]
        public void ContextMenu_DeleteResult_WhenRecycleBinNotSupportedAndFallbackIsAsk_AndUserConfirms_AttemptsPermanentDelete()
        {
            var apiMock = new Mock<IPublicAPI>();
            apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);
            apiMock.Setup(x => x.ShowMsgBox(
                    "plugin_explorer_move_to_recycle_bin_not_supported_confirm_permanent_delete",
                    "plugin_explorer_deletefilefolder",
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning,
                    MessageBoxResult.OK))
                .Returns(MessageBoxResult.OK);

            var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
            var settings = new Settings
            {
                DeleteToRecycleBin = true,
                RecycleBinFallback = Settings.RecycleBinFallbackOption.Ask,
                ConfirmBeforeDeleting = false
            };
            var menu = new ContextMenu(context, settings);

            var deleteResult = menu.LoadContextMenus(new Result
            {
                ContextData = new SearchResult { FullPath = @"\\localhost\nonexistent_share\file.txt", Type = ResultType.File }
            }).First(r => r.Title == "plugin_explorer_deletefilefolder");

            bool actionResult = deleteResult.Action(new ActionContext());

            ClassicAssert.IsFalse(actionResult);
            apiMock.Verify(x => x.ShowMsgBox(
                "plugin_explorer_move_to_recycle_bin_not_supported_confirm_permanent_delete",
                "plugin_explorer_deletefilefolder",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning,
                MessageBoxResult.OK), Times.Once);
            apiMock.Verify(x => x.ShowMsgError("plugin_explorer_fail_to_delete", It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void ContextMenu_DeleteResult_WhenRecycleBinNotSupportedAndFallbackIsPermanentDelete_SkipsPromptAndAttemptsPermanentDelete()
        {
            var apiMock = new Mock<IPublicAPI>();
            apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);

            var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
            var settings = new Settings
            {
                DeleteToRecycleBin = true,
                RecycleBinFallback = Settings.RecycleBinFallbackOption.PermanentDelete,
                ConfirmBeforeDeleting = false
            };
            var menu = new ContextMenu(context, settings);

            var deleteResult = menu.LoadContextMenus(new Result
            {
                ContextData = new SearchResult { FullPath = @"\\localhost\nonexistent_share\file.txt", Type = ResultType.File }
            }).First(r => r.Title == "plugin_explorer_deletefilefolder");

            bool actionResult = deleteResult.Action(new ActionContext());

            ClassicAssert.IsFalse(actionResult);
            apiMock.Verify(x => x.ShowMsgBox(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageBoxButton>(), It.IsAny<MessageBoxImage>(), It.IsAny<MessageBoxResult>()), Times.Never);
            apiMock.Verify(x => x.ShowMsgError("plugin_explorer_fail_to_delete", It.IsAny<string>()), Times.Once);
        }

        [Test]
        public void SettingsViewModel_DeleteToRecycleBin_TogglesRecycleBinFallbackVisibility()
        {
            var apiMock = new Mock<IPublicAPI>();
            apiMock.Setup(x => x.GetTranslation(It.IsAny<string>())).Returns<string>(k => k);

            var context = new PluginInitContext { API = apiMock.Object };
            Flow.Launcher.Plugin.Explorer.Main.Context = context;
            var settings = new Settings();
            var vm = new SettingsViewModel(context, settings);

            ClassicAssert.AreEqual(Visibility.Visible, vm.RecycleBinFallbackVisibility);

            vm.DeleteToRecycleBin = false;
            ClassicAssert.AreEqual(Visibility.Collapsed, vm.RecycleBinFallbackVisibility);
            ClassicAssert.IsFalse(settings.DeleteToRecycleBin);

            vm.SelectedRecycleBinFallback = vm.RecycleBinFallbackOptions.First(x => x.Value == Settings.RecycleBinFallbackOption.PermanentDelete);
            ClassicAssert.AreEqual(Settings.RecycleBinFallbackOption.PermanentDelete, settings.RecycleBinFallback);
        }
    }
}
