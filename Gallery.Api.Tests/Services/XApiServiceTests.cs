// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using System.Text.Json;
using Gallery.Api.Infrastructure.Options;
using Gallery.Api.Services;
using Gallery.Api.Tests.Support;
using Gallery.Api.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gallery.Api.Tests.Services;

/// <summary>
/// <c>XApiService</c> with a learning record store configured, driven directly because the shared test host
/// has none. What is asserted is the statement left in the queue.
/// </summary>
public class XApiServiceTests(DatabaseFixture fixture) : DatabaseTestBase(fixture)
{
    [Theory]
    [InlineData("viewed", false)]
    [InlineData("viewed", true)]
    [InlineData("previewed", false)]
    [InlineData("previewed", true)]
    public async Task An_article_statement_names_the_callers_team_or_none(string verb, bool onTeam)
    {
        var collection = TestData.Collection();
        var exhibit = TestData.Exhibit(collection.Id);
        var team = TestData.Team(exhibit.Id);
        var card = TestData.Card(collection.Id);
        var article = TestData.Article(collection.Id, card.Id);
        var user = TestData.User(name: "Reader");
        await Seed(collection, exhibit, team, card, article, user);
        if (onTeam)
        {
            await Seed(TestData.TeamUser(team.Id, user.Id));
        }

        await using var context = NewContext();
        var service = new XApiService(
            context,
            new ClaimsPrincipalBuilder().WithUserId(user.Id).WithClaim("iss", "https://identity.example.test").Build(),
            null,
            new XApiOptions
            {
                Username = "xapi-user",
                IssuerUrl = "",
                ApiUrl = "https://gallery.example.test/api/",
                UiUrl = "https://gallery-ui.example.test",
                EmailDomain = "",
                Platform = "Gallery"
            },
            new XApiQueueService(context, NullLogger<XApiQueueService>.Instance),
            NullLogger<XApiService>.Instance);

        var exhibitModel = new Exhibit { Id = exhibit.Id, CollectionId = collection.Id };
        var articleModel = new Article { Id = article.Id, CollectionId = collection.Id, CardId = card.Id, Name = article.Name };
        var cardModel = new Card { Id = card.Id, CollectionId = collection.Id, Name = card.Name };
        var collectionModel = new Collection { Id = collection.Id, Name = collection.Name };
        Assert.True(verb == "viewed"
            ? await service.ArticleViewedAsync(exhibitModel, articleModel, cardModel, collectionModel, Ct)
            : await service.ArticlePreviewedAsync(exhibitModel, articleModel, cardModel, collectionModel, Ct));

        await using var read = NewContext();
        var queued = Assert.Single(await read.XApiQueuedStatements.ToListAsync(Ct));
        Assert.Equal(verb, queued.Verb);
        Assert.Equal(onTeam ? team.Id : null, queued.TeamId);

        var statement = JsonDocument.Parse(queued.StatementJson).RootElement;
        Assert.Equal(user.Id.ToString(), statement.GetProperty("actor").GetProperty("account").GetProperty("name").GetString());
        Assert.Equal(exhibit.Id.ToString(), statement.GetProperty("context").GetProperty("registration").GetString());
        Assert.Equal(onTeam, statement.GetProperty("context").TryGetProperty("team", out _));
    }
}
