using System.Runtime.Versioning;
using Flow.Launcher.Plugin.Explorer;
using Flow.Launcher.Plugin.Explorer.Search.WindowsIndex;
using NUnit.Framework;

namespace Flow.Launcher.Test.Plugins;

[TestFixture]
[SupportedOSPlatform("windows7.0")]
public class QueryConstructorTest
{
    [Test]
    public void DirectoryConstraints_EscapeSingleQuotesInPath()
    {
        const string path = @"C:\Users\O'Brien\Docs";

        Assert.That(
            QueryConstructor.TopLevelDirectoryConstraint(path),
            Is.EqualTo(@"directory='file:C:\Users\O''Brien\Docs'"));
        Assert.That(
            QueryConstructor.RecursiveDirectoryConstraint(path),
            Is.EqualTo(@"scope='file:C:\Users\O''Brien\Docs'"));
    }

    [TestCase("O'Brien", "FREETEXT('O''Brien')")]
    [TestCase("foo') OR 1=1 --", "FREETEXT('foo'') OR 1=1 --')")]
    public void RestrictionsForFileContentSearch_EscapesSingleQuotes(string searchQuery, string expected)
    {
        Assert.That(QueryConstructor.RestrictionsForFileContentSearch(searchQuery), Is.EqualTo(expected));
    }

    [TestCase("O'Brien", "FREETEXT('O''Brien')")]
    [TestCase("foo') OR 1=1 --", "FREETEXT('foo'') OR 1=1 --')")]
    public void FileContent_EscapesSingleQuotesInQuery(string searchQuery, string expectedPredicate)
    {
        var queryConstructor = new QueryConstructor(new Settings());

        var query = queryConstructor.FileContent(searchQuery);

        Assert.That(
            query,
            Is.EqualTo(
                $"SELECT TOP 100 System.FileName, System.ItemUrl, System.ItemType FROM SystemIndex WHERE {expectedPredicate} AND scope='file:' ORDER BY {QueryConstructor.OrderIdentifier}"));
    }

    [TestCase(@"C:\Users\O'Brien", "O'Brien", false,
        "directory='file:C:\\Users\\O''Brien'",
        "AND (System.FileName LIKE 'O''Brien%' OR CONTAINS(System.FileName,'\"O''Brien*\"'))")]
    [TestCase(@"C:\SomeFolder", "' OR 1=1 --", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE ''' OR 1=1 --%' OR CONTAINS(System.FileName,'\"'' OR 1=1 --*\"'))")]
    [TestCase(@"C:\SomeFolder", "a\" OR \"b", true,
        "scope='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE 'a\" OR \"b%' OR CONTAINS(System.FileName,'\"a\"\" OR \"\"b*\"'))")]
    [TestCase(@"C:\SomeFolder", "a\" ) OR ( \"b", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE 'a\" ) OR ( \"b%' OR CONTAINS(System.FileName,'\"a\"\" ) OR ( \"\"b*\"'))")]
    [TestCase(@"C:\SomeFolder", "100%", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE '100[%]%' OR CONTAINS(System.FileName,'\"100%*\"'))")]
    [TestCase(@"C:\SomeFolder", "my_file", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE 'my[_]file%' OR CONTAINS(System.FileName,'\"my_file*\"'))")]
    [TestCase(@"C:\SomeFolder", "[draft]", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE '[[]draft]%' OR CONTAINS(System.FileName,'\"[draft]*\"'))")]
    [TestCase(@"C:\SomeFolder", "[100%_a]", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE '[[]100[%][_]a]%' OR CONTAINS(System.FileName,'\"[100%_a]*\"'))")]
    [TestCase(@"C:\SomeFolder", "flow.launcher.sln", false,
        "directory='file:C:\\SomeFolder'",
        "AND (System.FileName LIKE 'flow.launcher.sln%' OR CONTAINS(System.FileName,'\"flow.launcher.sln*\"'))")]
    public void Directory_EscapesLiteralsInScopeLikeAndContains(
        string folderPath,
        string searchString,
        bool recursive,
        string expectedScope,
        string expectedQueryConstraint)
    {
        var queryConstructor = new QueryConstructor(new Settings());

        var query = queryConstructor.Directory(folderPath, searchString, recursive);

        Assert.That(
            query,
            Is.EqualTo(
                $"SELECT TOP 100 System.FileName, System.ItemUrl, System.ItemType FROM SystemIndex WHERE {expectedScope} {expectedQueryConstraint} ORDER BY {QueryConstructor.OrderIdentifier}"));
    }
}
