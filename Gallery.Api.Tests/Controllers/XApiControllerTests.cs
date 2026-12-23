// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using System.Net;
using Gallery.Api.Data.Enumerations;
using Gallery.Api.Data.Models;
using Gallery.Api.Tests.Support;

namespace Gallery.Api.Tests.Controllers;

/// <summary>
/// <c>XApiController</c> with the shipped configuration, where no learning record store is configured, so
/// every statement is skipped and the routes answer 200 once the entities they name exist.
/// </summary>
/// <remarks>
/// The viewed and previewed routes apply the rule for reading an exhibit, and the observed routes need a
/// place on the team, an observer's place in the exhibit, or ViewExhibits. Both are checked whether or not a record store is configured.
/// </remarks>
public class XApiControllerTests(DatabaseFixture fixture, GalleryAppFactory factory) : ApiTestBase(fixture, factory)
{
    /// <summary>A request with no identity is answered with a 401; the anonymous client is the case under test.</summary>
    [Fact]
    public async Task ViewedExhibitWall_without_an_identity_is_unauthorized()
    {
        await AssertStatus(HttpStatusCode.Unauthorized, await Client().GetAsync($"api/xapi/viewed/exhibit/{Guid.NewGuid()}/wall", Ct));
    }

    [Fact]
    public async Task ViewedExhibitWall_is_answered_for_a_participant()
    {
        var (exhibit, team, _, _) = await SeedExhibit();
        var actor = await Actor().OnTeam(team).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/wall", Ct));
    }

    [Fact]
    public async Task ViewedExhibitArchive_is_answered_for_a_participant()
    {
        var (exhibit, team, _, _) = await SeedExhibit();
        var actor = await Actor().OnTeam(team).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/archive", Ct));
    }

    /// <summary>
    /// A near miss: every system permission but ViewExhibits, every permission on another exhibit of the
    /// same collection, and an observer's place on a team there.
    /// </summary>
    [Theory]
    [InlineData("viewed/exhibit/{exhibit}/wall")]
    [InlineData("viewed/exhibit/{exhibit}/archive")]
    [InlineData("viewed/exhibit/{exhibit}/card/{card}")]
    [InlineData("viewed/exhibit/{exhibit}/article/{article}")]
    [InlineData("previewed/exhibit/{exhibit}/article/{article}")]
    [InlineData("observed/exhibit/{exhibit}/team/{team}/wall")]
    [InlineData("observed/exhibit/{exhibit}/team/{team}/archive")]
    public async Task Every_route_is_forbidden_for_an_exhibit_the_caller_cannot_see(string route)
    {
        var (exhibit, team, card, article) = await SeedExhibit();
        var other = TestData.Exhibit(exhibit.CollectionId);
        await Seed(other);
        var actor = await Actor()
            .WithSystemPermissions([.. Enum.GetValues<SystemPermission>().Except([SystemPermission.ViewExhibits])])
            .OnExhibit(other, Enum.GetValues<ExhibitPermission>())
            .OnNewTeam(other.Id, observer: true)
            .SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden,
            await Client(actor).GetAsync(Route(route, exhibit, team, card, article), Ct));
    }

    /// <summary>An administrator is on no team of the exhibit, and holds exactly the permission to view it.</summary>
    [Theory]
    [InlineData("viewed/exhibit/{exhibit}/wall")]
    [InlineData("viewed/exhibit/{exhibit}/archive")]
    [InlineData("viewed/exhibit/{exhibit}/card/{card}")]
    [InlineData("viewed/exhibit/{exhibit}/article/{article}")]
    [InlineData("previewed/exhibit/{exhibit}/article/{article}")]
    [InlineData("observed/exhibit/{exhibit}/team/{team}/wall")]
    [InlineData("observed/exhibit/{exhibit}/team/{team}/archive")]
    public async Task Every_route_is_answered_for_a_caller_on_no_team_holding_exactly_ViewExhibits(string route)
    {
        var (exhibit, team, card, article) = await SeedExhibit();
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewExhibits).SeedAsync();

        await AssertStatus(HttpStatusCode.OK,
            await Client(actor).GetAsync(Route(route, exhibit, team, card, article), Ct));
    }

    [Fact]
    public async Task ViewedExhibitWall_is_answered_for_an_exhibit_member_holding_exactly_ViewExhibit()
    {
        var (exhibit, _, _, _) = await SeedExhibit();
        var actor = await Actor().OnExhibit(exhibit, [ExhibitPermission.ViewExhibit]).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/wall", Ct));
    }

    /// <summary>The caller can see both exhibits, so only the mismatch of the ids is under test.</summary>
    [Theory]
    [InlineData("viewed/exhibit/{exhibit}/card/{card}")]
    [InlineData("viewed/exhibit/{exhibit}/article/{article}")]
    [InlineData("previewed/exhibit/{exhibit}/article/{article}")]
    [InlineData("observed/exhibit/{exhibit}/team/{team}/wall")]
    [InlineData("observed/exhibit/{exhibit}/team/{team}/archive")]
    public async Task An_entity_of_another_exhibit_is_not_found(string route)
    {
        var (exhibit, _, _, _) = await SeedExhibit();
        var (_, team, card, article) = await SeedExhibit();

        await AssertProblem(HttpStatusCode.NotFound,
            await RootClient.GetAsync(Route(route, exhibit, team, card, article), Ct));
    }

    /// <summary>Two exhibits can share a collection, and an article posted during one is not shown in the other.</summary>
    [Fact]
    public async Task ViewedArticle_finds_an_article_posted_in_the_exhibit_but_not_from_another_of_its_collection()
    {
        var (exhibit, team, card, _) = await SeedExhibit();
        var other = TestData.Exhibit(exhibit.CollectionId);
        await Seed(other);
        var posted = TestData.Article(exhibit.CollectionId, card.Id, exhibit.Id);
        var postedElsewhere = TestData.Article(exhibit.CollectionId, card.Id, other.Id);
        await Seed(posted, postedElsewhere);
        var actor = await Actor().OnTeam(team).SeedAsync();

        await AssertStatus(HttpStatusCode.OK,
            await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/article/{posted.Id}", Ct));
        await AssertProblem(HttpStatusCode.NotFound,
            await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/article/{postedElsewhere.Id}", Ct));
    }

    [Fact]
    public async Task ViewedExhibitWall_reports_an_unknown_exhibit_as_not_found()
    {
        await AssertProblem(HttpStatusCode.NotFound, await RootClient.GetAsync($"api/xapi/viewed/exhibit/{Guid.NewGuid()}/wall", Ct));
    }

    [Fact]
    public async Task ViewedCard_is_answered_for_a_participant()
    {
        var (exhibit, team, card, _) = await SeedExhibit();
        var actor = await Actor().OnTeam(team).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/card/{card.Id}", Ct));
    }

    [Fact]
    public async Task ViewedCard_reports_an_unknown_card_as_not_found()
    {
        var (exhibit, _, _, _) = await SeedExhibit();

        await AssertProblem(HttpStatusCode.NotFound, await RootClient.GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/card/{Guid.NewGuid()}", Ct));
    }

    [Fact]
    public async Task ViewedArticle_is_answered_for_a_participant()
    {
        var (exhibit, team, _, article) = await SeedExhibit();
        var actor = await Actor().OnTeam(team).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/viewed/exhibit/{exhibit.Id}/article/{article.Id}", Ct));
    }

    /// <summary>An article with no card is answered with a 500 for a viewed or previewed article.</summary>
    [Theory]
    [InlineData("viewed")]
    [InlineData("previewed")]
    public async Task An_article_view_of_an_article_without_a_card_answers_a_server_error(string verb)
    {
        var (exhibit, team, _, _) = await SeedExhibit();
        var cardless = TestData.Article(exhibit.CollectionId, name: "Cardless");
        await Seed(cardless);
        var actor = await Actor().OnTeam(team).SeedAsync();

        var problem = await AssertProblem(HttpStatusCode.InternalServerError,
            await Client(actor).GetAsync($"api/xapi/{verb}/exhibit/{exhibit.Id}/article/{cardless.Id}", Ct));

        Assert.Equal("Nullable object must have a value.", problem.Detail);
    }

    [Fact]
    public async Task PreviewedArticle_is_answered_for_a_participant()
    {
        var (exhibit, team, _, article) = await SeedExhibit();
        var actor = await Actor().OnTeam(team).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/previewed/exhibit/{exhibit.Id}/article/{article.Id}", Ct));
    }

    [Fact]
    public async Task ObservedExhibitWall_is_answered_for_an_observer()
    {
        var (exhibit, team, _, _) = await SeedExhibit();
        var actor = await Actor().OnTeam(team, observer: true).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/xapi/observed/exhibit/{exhibit.Id}/team/{team.Id}/wall", Ct));
    }

    /// <summary>An observer on one team watches the others of the exhibit; a participant does not.</summary>
    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Forbidden)]
    public async Task ObservedExhibitWall_of_a_sibling_team_is_answered_only_for_an_observer(bool observer, HttpStatusCode expected)
    {
        var (exhibit, team, _, _) = await SeedExhibit();
        var actor = await Actor().OnNewTeam(exhibit.Id, observer).SeedAsync();

        await AssertStatus(expected, await Client(actor).GetAsync($"api/xapi/observed/exhibit/{exhibit.Id}/team/{team.Id}/wall", Ct));
    }

    /// <summary>Whoever edits or manages the exhibit can open its teams, but records no activity in one they are not on.</summary>
    [Theory]
    [InlineData("wall")]
    [InlineData("archive")]
    public async Task Observed_routes_are_forbidden_for_an_exhibit_manager_on_no_team(string page)
    {
        var (exhibit, team, _, _) = await SeedExhibit();
        var client = Client(await Actor().OnExhibit(exhibit, Enum.GetValues<ExhibitPermission>()).SeedAsync());

        await AssertStatus(HttpStatusCode.OK, await client.GetAsync($"api/teams/{team.Id}", Ct));
        await AssertProblem(HttpStatusCode.Forbidden, await client.GetAsync($"api/xapi/observed/exhibit/{exhibit.Id}/team/{team.Id}/{page}", Ct));
    }

    [Fact]
    public async Task ObservedExhibitArchive_reports_an_unknown_team_as_not_found()
    {
        var (exhibit, _, _, _) = await SeedExhibit();

        await AssertProblem(HttpStatusCode.NotFound,
            await RootClient.GetAsync($"api/xapi/observed/exhibit/{exhibit.Id}/team/{Guid.NewGuid()}/archive", Ct));
    }

    private static string Route(string route, ExhibitEntity exhibit, TeamEntity team, CardEntity card, ArticleEntity article) =>
        "api/xapi/" + route
            .Replace("{exhibit}", exhibit.Id.ToString())
            .Replace("{team}", team.Id.ToString())
            .Replace("{card}", card.Id.ToString())
            .Replace("{article}", article.Id.ToString());

    private async Task<(ExhibitEntity Exhibit, TeamEntity Team, CardEntity Card, ArticleEntity Article)> SeedExhibit()
    {
        var collection = TestData.Collection();
        var exhibit = TestData.Exhibit(collection.Id);
        var team = TestData.Team(exhibit.Id);
        var card = TestData.Card(collection.Id);
        var article = TestData.Article(collection.Id, card.Id);
        await Seed(collection, exhibit, team, card, article);

        return (exhibit, team, card, article);
    }
}
