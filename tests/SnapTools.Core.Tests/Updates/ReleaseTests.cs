using System.Text.Json;
using Shouldly;
using SnapTools.Core.Updates;
using Xunit;

namespace SnapTools.Core.Tests.Updates;

public sealed class ReleaseTests
{
    [Fact]
    public void Versions_follow_the_semantic_order()
    {
        string[] ordered = ["0.9.0", "1.0.0-1", "1.0.0-alpha", "1.0.0-alpha.1", "1.0.0-alpha.2", "1.0.0-alpha.10", "1.0.0-beta.1", "1.0.0-rc.1", "1.0.0", "1.0.1-alpha.1", "1.0.1", "1.2.0", "1.10.0", "2.0.0"];
        var versions = ordered.Select(v => ReleaseVersion.Parse(v).ShouldNotBeNull()).ToList();
        for (int i = 0; i < versions.Count; i++)
        {
            for (int j = 0; j < versions.Count; j++) Math.Sign(versions[i].CompareTo(versions[j])).ShouldBe(Math.Sign(i.CompareTo(j)), $"{ordered[i]} y {ordered[j]}");
            versions[i].ToString().ShouldBe(ordered[i]);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nightly")]
    [InlineData("1.0")]
    [InlineData("1.0.0-")]
    [InlineData("1.0.0/../../otro")]
    [InlineData("1.0.0 & calc")]
    [InlineData("1.0.0\n")]
    [InlineData("99999999999.0.0")]
    public void What_is_not_a_version_is_rejected(string? text) => ReleaseVersion.Parse(text).ShouldBeNull();

    [Theory]
    [InlineData("1.0.0-alpha.1", "1.1.0-alpha.1")] // quien usa una preliminar recibe las demás
    [InlineData("1.0.0-rc.1", "1.1.0-alpha.1")]
    [InlineData("0.9.0", "1.0.0")] // y el resto, solo las definitivas
    [InlineData("1.0.0", null)]
    [InlineData("1.1.0-alpha.1", null)]
    [InlineData("3.0.0", null)]
    public void Finds_the_newest_version_for_each_user(string current, string? expected)
    {
        const string Json = """
            [
              { "tag_name": "v2.0.0", "draft": true, "prerelease": false },
              { "tag_name": "v1.0.0", "draft": false, "prerelease": false, "assets": [] },
              { "tag_name": "v1.1.0-alpha.1", "draft": false, "prerelease": true },
              { "tag_name": "pruebas", "draft": false },
              { "tag_name": null, "draft": false },
              { "tag_name": "v1.0.0-rc.1", "draft": false, "prerelease": true }
            ]
            """;
        ReleaseFeed.FindNewer(Json, ReleaseVersion.Parse(current)!)?.ToString().ShouldBe(expected);
    }

    [Fact]
    public void An_empty_list_has_no_news_and_an_error_page_is_not_taken_for_one()
    {
        var current = ReleaseVersion.Parse("1.0.0")!;
        ReleaseFeed.FindNewer("[]", current).ShouldBeNull();
        Should.Throw<JsonException>(() => ReleaseFeed.FindNewer("""{ "message": "Not Found" }""", current));
        Should.Throw<JsonException>(() => ReleaseFeed.FindNewer("<html>", current));
    }
}
