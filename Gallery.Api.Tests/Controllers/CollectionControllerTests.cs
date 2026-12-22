// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Gallery.Api.Data.Enumerations;
using Gallery.Api.Data.Models;
using Gallery.Api.Tests.Support;
using Gallery.Api.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace Gallery.Api.Tests.Controllers;

/// <summary>
/// <c>CollectionController</c> over HTTP. A collection gate passes on the system permission or on the
/// matching collection permission of a membership; the near misses are a neighbouring permission on the
/// collection and the right permission on another collection.
/// </summary>
public class CollectionControllerTests(DatabaseFixture fixture, GalleryAppFactory factory) : ApiTestBase(fixture, factory)
{
    // ---- GetAll / GetMine ----------------------------------------------------------------------

    [Fact]
    public async Task GetAll_returns_every_collection_to_a_caller_holding_ViewCollections()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        var collections = await ReadAsync<List<Collection>>(await Client(actor).GetAsync("api/collections", Ct));

        Assert.Contains(collections, x => x.Id == collection.Id);
    }

    /// <summary>Without ViewCollections the list is the caller's own memberships, with their permissions attached.</summary>
    [Fact]
    public async Task GetAll_returns_only_the_member_s_collections_with_their_permissions()
    {
        var mine = await SeedCollection("Mine");
        var other = await SeedCollection("Other");
        var actor = await Actor().OnCollection(mine, [CollectionPermission.ViewCollection]).SeedAsync();

        var collections = await ReadAsync<List<Collection>>(await Client(actor).GetAsync("api/collections", Ct));

        var listed = Assert.Single(collections);
        Assert.Equal(mine.Id, listed.Id);
        Assert.Equal(["ViewCollection"], listed.CollectionPermissions);
    }

    /// <summary>ViewExhibits lists every exhibit, so it lists the collections they are found through, and no empty one.</summary>
    [Fact]
    public async Task GetAll_names_the_collection_of_every_exhibit_to_a_caller_holding_only_ViewExhibits()
    {
        var collection = await SeedCollection("Holds an exhibit");
        await SeedCollection("Empty");
        await Seed(TestData.Exhibit(collection.Id));
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewExhibits).SeedAsync();

        var collections = await ReadAsync<List<Collection>>(await Client(actor).GetAsync("api/collections", Ct));

        var listed = Assert.Single(collections);
        Assert.Equal((collection.Id, "Holds an exhibit"), (listed.Id, listed.Name));
    }

    /// <summary>A request with no identity is answered with a 401; the anonymous client is the case under test.</summary>
    [Fact]
    public async Task GetAll_without_an_identity_is_unauthorized()
    {
        await AssertStatus(HttpStatusCode.Unauthorized, await Client().GetAsync("api/collections", Ct));
    }

    [Fact]
    public async Task GetMine_returns_the_collections_of_the_caller_s_exhibit_teams()
    {
        var collection = await SeedCollection("Played");
        var exhibit = TestData.Exhibit(collection.Id);
        var team = TestData.Team(exhibit.Id);
        await Seed(exhibit, team);
        await SeedCollection("Unplayed");
        var actor = await Actor().OnTeam(team).SeedAsync();

        var collections = await ReadAsync<List<Collection>>(await Client(actor).GetAsync("api/my-collections", Ct));

        Assert.Equal(collection.Id, Assert.Single(collections).Id);
    }

    // ---- Get -----------------------------------------------------------------------------------

    [Fact]
    public async Task Get_returns_the_collection_to_a_caller_holding_ViewCollections()
    {
        var collection = await SeedCollection("Readable");
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        var got = await ReadAsync<Collection>(await Client(actor).GetAsync($"api/collections/{collection.Id}", Ct));

        Assert.Equal(("Readable", "Seeded by TestData.Collection"), (got.Name, got.Description));
    }

    [Fact]
    public async Task Get_returns_the_collection_to_a_member_holding_ViewCollection()
    {
        var collection = await SeedCollection();
        var actor = await Actor().OnCollection(collection, [CollectionPermission.ViewCollection]).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).GetAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Get_is_forbidden_for_a_caller_holding_only_EditCollection()
    {
        var collection = await SeedCollection();
        var actor = await Actor().OnCollection(collection, [CollectionPermission.EditCollection]).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).GetAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Get_is_forbidden_for_a_caller_holding_ViewCollection_only_on_another_collection()
    {
        var collection = await SeedCollection();
        var actor = await Actor().OnNewCollection(CollectionPermission.ViewCollection).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).GetAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Get_is_forbidden_for_a_caller_holding_only_ViewExhibits()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewExhibits).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).GetAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Get_reports_an_unknown_collection_as_not_found()
    {
        await AssertProblem(HttpStatusCode.NotFound, await RootClient.GetAsync($"api/collections/{Guid.NewGuid()}", Ct));
    }

    // ---- Create --------------------------------------------------------------------------------

    /// <summary>The creator becomes the collection's Manager, which is what lets a Content Developer edit what they made.</summary>
    [Fact]
    public async Task Create_persists_the_collection_and_makes_the_creator_its_manager()
    {
        var actor = await Actor().WithSystemPermissions(SystemPermission.CreateCollections).SeedAsync();

        var response = await Client(actor).PostAsJsonAsync("api/collections", new { name = "Created", description = "New" }, Ct);

        await AssertStatus(HttpStatusCode.Created, response);
        var created = await ReadAsync<Collection>(response);
        await using var db = NewContext();
        Assert.Equal(actor.Id, (await db.Collections.SingleAsync(x => x.Id == created.Id, Ct)).CreatedBy);
        var membership = await db.CollectionMemberships.SingleAsync(x => x.CollectionId == created.Id, Ct);
        Assert.Equal((actor.Id, TestData.MembershipRoles.Manager), (membership.UserId.Value, membership.RoleId));
    }

    [Fact]
    public async Task Create_is_forbidden_for_a_caller_holding_only_ViewCollections()
    {
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PostAsJsonAsync("api/collections", new { name = "Nope" }, Ct));
    }

    // ---- Copy ----------------------------------------------------------------------------------

    [Fact]
    public async Task Copy_creates_a_collection_with_copies_of_the_cards_and_articles()
    {
        var collection = await SeedCollection("Original");
        var card = TestData.Card(collection.Id);
        var article = TestData.Article(collection.Id, card.Id, name: "Copied Article");
        await Seed(card, article);

        var response = await RootClient.PostAsync($"api/collections/{collection.Id}/copy", null, Ct);

        await AssertStatus(HttpStatusCode.Created, response);
        var copy = await ReadAsync<Collection>(response);
        Assert.Equal("Original - Root", copy.Name);
        await using var db = NewContext();
        var copiedCard = await db.Cards.SingleAsync(x => x.CollectionId == copy.Id, Ct);
        var copiedArticle = await db.Articles.SingleAsync(x => x.CollectionId == copy.Id, Ct);
        Assert.Equal(copiedCard.Id, copiedArticle.CardId);
    }

    /// <summary>A copy holds the template articles only: an article posted during an exhibit stays with that exhibit.</summary>
    [Fact]
    public async Task Copy_leaves_out_an_exhibit_s_posted_article()
    {
        var collection = await SeedCollection("Played");
        var exhibit = TestData.Exhibit(collection.Id);
        await Seed(exhibit,
            TestData.Article(collection.Id, name: "Template"),
            TestData.Article(collection.Id, exhibitId: exhibit.Id, name: "Posted During Play"));

        var copy = await ReadAsync<Collection>(await RootClient.PostAsync($"api/collections/{collection.Id}/copy", null, Ct));

        await using var db = NewContext();
        var copied = await db.Articles.SingleAsync(x => x.CollectionId == copy.Id, Ct);
        Assert.Equal(("Template", null), (copied.Name, copied.ExhibitId));
    }

    [Fact]
    public async Task Copy_is_allowed_for_a_caller_holding_CreateCollections_and_ViewCollection_on_it()
    {
        var collection = await SeedCollection();
        var actor = await Actor()
            .WithSystemPermissions(SystemPermission.CreateCollections)
            .OnCollection(collection, [CollectionPermission.ViewCollection])
            .SeedAsync();

        await AssertStatus(HttpStatusCode.Created, await Client(actor).PostAsync($"api/collections/{collection.Id}/copy", null, Ct));
    }

    [Fact]
    public async Task Copy_creates_the_copy_for_a_caller_holding_CreateCollections_and_ViewCollections()
    {
        var collection = await SeedCollection("Original");
        var actor = await Actor()
            .WithSystemPermissions(SystemPermission.CreateCollections, SystemPermission.ViewCollections)
            .SeedAsync();

        var response = await Client(actor).PostAsync($"api/collections/{collection.Id}/copy", null, Ct);

        await AssertStatus(HttpStatusCode.Created, response);
        var copy = await ReadAsync<Collection>(response);
        await using var db = NewContext();
        Assert.Equal("Original - Test Actor", (await db.Collections.SingleAsync(x => x.Id == copy.Id, Ct)).Name);
    }

    [Fact]
    public async Task Copy_is_forbidden_for_a_caller_holding_only_CreateCollections()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.CreateCollections).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PostAsync($"api/collections/{collection.Id}/copy", null, Ct));
    }

    [Fact]
    public async Task Copy_is_forbidden_for_a_caller_holding_CreateCollections_and_ViewCollection_only_on_another_collection()
    {
        var collection = await SeedCollection();
        var actor = await Actor()
            .WithSystemPermissions(SystemPermission.CreateCollections)
            .OnNewCollection(CollectionPermission.ViewCollection)
            .SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PostAsync($"api/collections/{collection.Id}/copy", null, Ct));
    }

    [Fact]
    public async Task Copy_is_forbidden_for_a_caller_holding_only_ViewCollections()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PostAsync($"api/collections/{collection.Id}/copy", null, Ct));
    }

    [Fact]
    public async Task Copy_reports_an_unknown_collection_as_not_found()
    {
        await AssertProblem(HttpStatusCode.NotFound, await RootClient.PostAsync($"api/collections/{Guid.NewGuid()}/copy", null, Ct));
    }

    // ---- Update --------------------------------------------------------------------------------

    [Fact]
    public async Task Update_persists_the_change_for_a_member_holding_EditCollection()
    {
        var collection = await SeedCollection("Before");
        var actor = await Actor().OnCollection(collection, [CollectionPermission.EditCollection]).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).PutAsJsonAsync($"api/collections/{collection.Id}",
            new { id = collection.Id, name = "After", description = "Edited" }, Ct));

        await using var db = NewContext();
        var stored = await db.Collections.SingleAsync(x => x.Id == collection.Id, Ct);
        Assert.Equal(("After", actor.Id), (stored.Name, stored.ModifiedBy.Value));
    }

    [Fact]
    public async Task Update_is_allowed_for_a_caller_holding_EditCollections()
    {
        var collection = await SeedCollection("Before");
        var actor = await Actor().WithSystemPermissions(SystemPermission.EditCollections).SeedAsync();

        await AssertStatus(HttpStatusCode.OK, await Client(actor).PutAsJsonAsync($"api/collections/{collection.Id}",
            new { id = collection.Id, name = "After" }, Ct));
    }

    [Fact]
    public async Task Update_is_forbidden_for_a_caller_holding_only_ViewCollection()
    {
        var collection = await SeedCollection("Before");
        var actor = await Actor().OnCollection(collection, [CollectionPermission.ViewCollection]).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PutAsJsonAsync($"api/collections/{collection.Id}",
            new { id = collection.Id, name = "After" }, Ct));

        await using var db = NewContext();
        Assert.Equal("Before", (await db.Collections.SingleAsync(x => x.Id == collection.Id, Ct)).Name);
    }

    [Fact]
    public async Task Update_is_forbidden_for_a_caller_holding_EditCollection_only_on_another_collection()
    {
        var collection = await SeedCollection("Before");
        var actor = await Actor().OnNewCollection(CollectionPermission.EditCollection).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PutAsJsonAsync($"api/collections/{collection.Id}",
            new { id = collection.Id, name = "After" }, Ct));
    }

    [Fact]
    public async Task Update_is_forbidden_for_a_caller_holding_only_ViewCollections()
    {
        var collection = await SeedCollection("Before");
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).PutAsJsonAsync($"api/collections/{collection.Id}",
            new { id = collection.Id, name = "After" }, Ct));

        await using var db = NewContext();
        Assert.Equal("Before", (await db.Collections.SingleAsync(x => x.Id == collection.Id, Ct)).Name);
    }

    // ---- Delete --------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_removes_the_collection_and_its_cards_for_a_member_holding_ManageCollection()
    {
        var collection = await SeedCollection();
        var card = TestData.Card(collection.Id);
        await Seed(card);
        var actor = await Actor().OnCollection(collection, [CollectionPermission.ManageCollection]).SeedAsync();

        await AssertStatus(HttpStatusCode.NoContent, await Client(actor).DeleteAsync($"api/collections/{collection.Id}", Ct));

        await using var db = NewContext();
        Assert.False(await db.Collections.AnyAsync(x => x.Id == collection.Id, Ct));
        Assert.False(await db.Cards.AnyAsync(x => x.Id == card.Id, Ct));
    }

    [Fact]
    public async Task Delete_is_allowed_for_a_caller_holding_ManageCollections()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.ManageCollections).SeedAsync();

        await AssertStatus(HttpStatusCode.NoContent, await Client(actor).DeleteAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Delete_is_forbidden_for_a_caller_holding_only_EditCollection()
    {
        var collection = await SeedCollection();
        var actor = await Actor().OnCollection(collection, [CollectionPermission.EditCollection]).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).DeleteAsync($"api/collections/{collection.Id}", Ct));

        await using var db = NewContext();
        Assert.True(await db.Collections.AnyAsync(x => x.Id == collection.Id, Ct));
    }

    [Fact]
    public async Task Delete_is_forbidden_for_a_caller_holding_ManageCollection_only_on_another_collection()
    {
        var collection = await SeedCollection();
        var actor = await Actor().OnNewCollection(CollectionPermission.ManageCollection).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).DeleteAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Delete_is_forbidden_for_a_caller_holding_only_EditCollections()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.EditCollections).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).DeleteAsync($"api/collections/{collection.Id}", Ct));

        await using var db = NewContext();
        Assert.True(await db.Collections.AnyAsync(x => x.Id == collection.Id, Ct));
    }

    [Fact]
    public async Task Delete_reports_an_unknown_collection_as_not_found()
    {
        await AssertProblem(HttpStatusCode.NotFound, await RootClient.DeleteAsync($"api/collections/{Guid.NewGuid()}", Ct));
    }

    // ---- Download / Upload ---------------------------------------------------------------------

    [Fact]
    public async Task DownloadJson_returns_the_collection_file_to_a_member_holding_ViewCollection()
    {
        var collection = await SeedCollection("Exported");
        await Seed(TestData.Card(collection.Id, "Exported Card"));
        var actor = await Actor().OnCollection(collection, [CollectionPermission.ViewCollection]).SeedAsync();

        var response = await Client(actor).GetAsync($"api/collections/{collection.Id}/json", Ct);

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Equal("Exported.json", response.Content.Headers.ContentDisposition?.FileName);
        Assert.Contains("Exported Card", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task DownloadJson_is_forbidden_for_a_caller_holding_ViewCollection_only_on_another_collection()
    {
        var collection = await SeedCollection();
        var actor = await Actor().OnNewCollection(CollectionPermission.ViewCollection).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).GetAsync($"api/collections/{collection.Id}/json", Ct));
    }

    [Fact]
    public async Task DownloadJson_returns_the_collection_file_to_a_caller_holding_ViewCollections()
    {
        var collection = await SeedCollection("Exported");
        await Seed(TestData.Card(collection.Id, "Exported Card"));
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        var response = await Client(actor).GetAsync($"api/collections/{collection.Id}/json", Ct);

        await AssertStatus(HttpStatusCode.OK, response);
        Assert.Contains("Exported Card", await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task DownloadJson_is_forbidden_for_a_caller_holding_only_ViewExhibits()
    {
        var collection = await SeedCollection();
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewExhibits).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden, await Client(actor).GetAsync($"api/collections/{collection.Id}/json", Ct));
    }

    /// <summary>A downloaded file uploads as a new collection holding the same cards.</summary>
    [Fact]
    public async Task UploadJson_creates_a_copy_of_a_downloaded_collection()
    {
        var collection = await SeedCollection("Round Trip");
        await Seed(TestData.Card(collection.Id, "Round Trip Card"));
        var file = await (await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct)).Content.ReadAsByteArrayAsync(Ct);

        var uploaded = await ReadAsync<Collection>(await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        await using var db = NewContext();
        Assert.Equal("Round Trip Card", (await db.Cards.SingleAsync(x => x.CollectionId == uploaded.Id, Ct)).Name);
    }

    /// <summary>A collection file holds the templates only: an exhibit's own articles stay private to that exhibit.</summary>
    [Fact]
    public async Task DownloadJson_holds_the_templates_but_no_exhibit_s_articles()
    {
        var collection = await SeedCollection("Downloaded");
        var exhibit = TestData.Exhibit(collection.Id);
        await Seed(exhibit,
            TestData.Article(collection.Id, name: "Template"),
            TestData.Article(collection.Id, exhibitId: exhibit.Id, name: "Posted During Play"));

        var response = await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct);

        await AssertStatus(HttpStatusCode.OK, response);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.Contains("Template", body);
        Assert.DoesNotContain("Posted During Play", body);
    }

    /// <summary>
    /// A collection file keeps its templates only. An article that names an exhibit is left out, so a file cannot push
    /// content into that exhibit, and a card it names gets a new id in the new collection.
    /// </summary>
    [Fact]
    public async Task UploadJson_keeps_the_templates_and_leaves_out_an_article_naming_an_exhibit()
    {
        var target = await SeedCollection("Target");
        var exhibit = TestData.Exhibit(target.Id);
        await Seed(exhibit);
        var cardId = Guid.NewGuid();
        var file = Encoding.UTF8.GetBytes($$"""
            {
              "Collection": { "Id": "{{target.Id}}", "Name": "Imported" },
              "Cards": [ { "Id": "{{cardId}}", "Name": "Card" } ],
              "Articles": [
                { "Id": "{{Guid.NewGuid()}}", "Name": "Template", "CollectionId": "{{target.Id}}", "CardId": "{{cardId}}" },
                { "Id": "{{Guid.NewGuid()}}", "Name": "Pushed", "CollectionId": "{{target.Id}}", "ExhibitId": "{{exhibit.Id}}" } ]
            }
            """);

        var uploaded = await ReadAsync<Collection>(await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        await using var db = NewContext();
        var article = await db.Articles.SingleAsync(x => x.CollectionId == uploaded.Id, Ct);
        var card = await db.Cards.SingleAsync(x => x.CollectionId == uploaded.Id, Ct);
        Assert.Equal(("Template", (Guid?)null, (Guid?)card.Id), (article.Name, article.ExhibitId, article.CardId));
        Assert.NotEqual(cardId, card.Id);
        Assert.False(await db.Articles.AnyAsync(x => x.Name == "Pushed", Ct));
    }

    [Fact]
    public async Task UploadJson_creates_the_collection_for_a_caller_holding_CreateCollections()
    {
        var collection = await SeedCollection("Uploaded");
        var file = await (await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct)).Content.ReadAsByteArrayAsync(Ct);
        var actor = await Actor().WithSystemPermissions(SystemPermission.CreateCollections).SeedAsync();

        var uploaded = await ReadAsync<Collection>(await Client(actor).PostAsync("api/collections/json", Upload(file), Ct));

        await using var db = NewContext();
        Assert.Equal(actor.Id, (await db.Collections.SingleAsync(x => x.Id == uploaded.Id, Ct)).CreatedBy);
    }

    [Fact]
    public async Task UploadJson_is_forbidden_for_a_caller_holding_only_ViewCollections()
    {
        var actor = await Actor().WithSystemPermissions(SystemPermission.ViewCollections).SeedAsync();

        await AssertProblem(HttpStatusCode.Forbidden,
            await Client(actor).PostAsync("api/collections/json", Upload(Encoding.UTF8.GetBytes("{}")), Ct));
    }

    /// <summary>The collection file keeps an article's status as its stored number, not the color name the API answers with.</summary>
    [Fact]
    public async Task DownloadJson_writes_an_article_s_status_as_its_number()
    {
        var collection = await SeedCollection("Exported");
        await Seed(TestData.Article(collection.Id, status: ItemStatus.Red));

        var response = await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct);

        await AssertStatus(HttpStatusCode.OK, response);
        using var file = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var status = Assert.Single(file.RootElement.GetProperty("Articles").GetProperty("$values").EnumerateArray()).GetProperty("Status");
        Assert.Equal((JsonValueKind.Number, 10), (status.ValueKind, status.GetInt32()));
    }

    [Fact]
    public async Task UploadJson_keeps_each_article_s_status_from_a_downloaded_file()
    {
        var collection = await SeedCollection("Round Trip");
        await Seed(TestData.Article(collection.Id, status: ItemStatus.Orange));
        var file = await (await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct)).Content.ReadAsByteArrayAsync(Ct);

        var uploaded = await ReadAsync<Collection>(await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.Equal(ItemStatus.Orange, await ReadBack(db => db.Articles.Where(x => x.CollectionId == uploaded.Id).Select(x => x.Status).SingleAsync(Ct)));
    }

    /// <summary>An uploaded article status number that no member names is stored as it is.</summary>
    [Fact]
    public async Task UploadJson_stores_an_article_status_number_no_member_names()
    {
        var collection = await SeedCollection("Odd Status");
        await Seed(TestData.Article(collection.Id, status: ItemStatus.Red));
        var downloaded = await (await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct)).Content.ReadAsStringAsync(Ct);
        var file = Encoding.UTF8.GetBytes(downloaded.Replace("\"Status\":10", "\"Status\":30"));

        var uploaded = await ReadAsync<Collection>(await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.Equal(30, await ReadBack(db => db.Articles.Where(x => x.CollectionId == uploaded.Id).Select(x => (int)x.Status).SingleAsync(Ct)));
    }

    /// <summary>The upload reads statuses as numbers only: a file naming a status, by color or by legacy name, is refused as not valid JSON.</summary>
    [Theory]
    [InlineData("\"Red\"")]
    [InlineData("\"Closed\"")]
    public async Task UploadJson_answers_a_file_whose_article_status_is_a_name_with_a_bad_request(string named)
    {
        var collection = await SeedCollection("Named Status");
        await Seed(TestData.Article(collection.Id, status: ItemStatus.Red));
        var downloaded = await (await RootClient.GetAsync($"api/collections/{collection.Id}/json", Ct)).Content.ReadAsStringAsync(Ct);
        var file = Encoding.UTF8.GetBytes(downloaded.Replace("\"Status\":10", $"\"Status\":{named}"));

        var problem = await AssertProblem(HttpStatusCode.BadRequest, await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.Equal("The uploaded file is not valid JSON.", problem.Title);
        Assert.Equal(["Named Status"], await ReadBack(db => db.Collections.Select(x => x.Name).ToListAsync(Ct)));
    }

    /// <summary>
    /// A hand-written file can leave out the records' ids. Each such record is imported with a new id; none is taken
    /// for a second listing of another.
    /// </summary>
    [Fact]
    public async Task UploadJson_imports_cards_and_articles_that_have_no_id()
    {
        var file = Encoding.UTF8.GetBytes("""
            {
              "Collection": { "Name": "No Ids" },
              "Cards": [ { "Name": "Card One" }, { "Name": "Card Two" } ],
              "Articles": [ { "Name": "Article One" }, { "Name": "Article Two" } ]
            }
            """);

        var uploaded = await ReadAsync<Collection>(await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.Equal(["Card One", "Card Two"],
            await ReadBack(db => db.Cards.Where(x => x.CollectionId == uploaded.Id).Select(x => x.Name).OrderBy(x => x).ToListAsync(Ct)));
        Assert.Equal(["Article One", "Article Two"],
            await ReadBack(db => db.Articles.Where(x => x.CollectionId == uploaded.Id).Select(x => x.Name).OrderBy(x => x).ToListAsync(Ct)));
    }

    /// <summary>A record without an id cannot be named, so an article naming the empty id names no card in the file.</summary>
    [Fact]
    public async Task UploadJson_answers_an_article_naming_the_empty_id_as_its_card_with_a_bad_request()
    {
        var file = Encoding.UTF8.GetBytes("""
            {
              "Collection": { "Name": "Empty Card Id" },
              "Cards": [ { "Name": "Card" } ],
              "Articles": [ { "Name": "Article", "CardId": "00000000-0000-0000-0000-000000000000" } ]
            }
            """);

        await AssertProblem(HttpStatusCode.BadRequest, await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.False(await ReadBack(db => db.Collections.AnyAsync(x => x.Name.StartsWith("Empty Card Id"), Ct)));
    }

    /// <summary>
    /// An uploaded article whose url is not http or https refuses the upload, with a reason that names the article and
    /// says how to fix it, and nothing is saved.
    /// </summary>
    [Theory]
    [InlineData("javascript:alert(document.domain)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    public async Task UploadJson_answers_an_article_url_that_is_not_http_or_https_with_a_bad_request_and_saves_nothing(string url)
    {
        var articleId = Guid.NewGuid();
        var file = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            Collection = new { Name = "Scripted" },
            Cards = new[] { new { Name = "Scripted Card" } },
            Articles = new object[]
            {
                new { Name = "Allowed", Url = "https://news.example/a" },
                new { Id = articleId, Name = "Scripted Article", Url = url }
            }
        }));

        var problem = await AssertProblem(HttpStatusCode.BadRequest, await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.Equal(RefusedUrl("Scripted Article", articleId), problem.Title);
        Assert.False(await ReadBack(db => db.Collections.AnyAsync(x => x.Name.StartsWith("Scripted"), Ct)));
        Assert.False(await ReadBack(db => db.Cards.AnyAsync(x => x.Name == "Scripted Card", Ct)));
        Assert.False(await ReadBack(db => db.Articles.AnyAsync(x => x.Name == "Allowed", Ct)));
    }

    [Fact]
    public async Task UploadJson_keeps_an_empty_or_https_article_url()
    {
        var file = Encoding.UTF8.GetBytes("""
            {
              "Collection": { "Name": "Urls" },
              "Articles": [ { "Name": "A", "Url": "https://news.example/a" }, { "Name": "B", "Url": "" }, { "Name": "C" } ]
            }
            """);

        var uploaded = await ReadAsync<Collection>(await RootClient.PostAsync("api/collections/json", Upload(file), Ct));

        Assert.Equal(["https://news.example/a", "", null],
            await ReadBack(db => db.Articles.Where(x => x.CollectionId == uploaded.Id).OrderBy(x => x.Name).Select(x => x.Url).ToListAsync(Ct)));
    }

    /// <summary>
    /// An article stored before urls were checked refuses a copy, with a reason that names it and says how to fix it.
    /// Nothing is saved, and the original is left as it is.
    /// </summary>
    [Fact]
    public async Task Copy_answers_a_stored_javascript_url_with_a_bad_request_and_saves_nothing()
    {
        var collection = await SeedCollection("Legacy");
        var card = TestData.Card(collection.Id);
        var legacy = TestData.Article(collection.Id, card.Id, name: "Legacy Article");
        legacy.Url = "javascript:alert(1)";
        await Seed(card, legacy, TestData.Article(collection.Id, card.Id, name: "Allowed Article"));

        var problem = await AssertProblem(HttpStatusCode.BadRequest, await RootClient.PostAsync($"api/collections/{collection.Id}/copy", null, Ct));

        Assert.Equal(RefusedUrl("Legacy Article", legacy.Id), problem.Title);
        Assert.Equal(["Legacy"], await ReadBack(db => db.Collections.Select(x => x.Name).ToListAsync(Ct)));
        Assert.Equal(1, await ReadBack(db => db.Cards.CountAsync(Ct)));
        Assert.Equal(2, await ReadBack(db => db.Articles.CountAsync(Ct)));
        Assert.Equal("javascript:alert(1)", await ReadBack(db => db.Articles.Where(x => x.Id == legacy.Id).Select(x => x.Url).SingleAsync(Ct)));
    }

    [Fact]
    public async Task UploadJson_answers_a_file_that_is_not_json_with_a_bad_request()
    {
        var problem = await AssertProblem(HttpStatusCode.BadRequest,
            await RootClient.PostAsync("api/collections/json", Upload(Encoding.UTF8.GetBytes("not json")), Ct));

        Assert.Equal("The uploaded file is not valid JSON.", problem.Title);
    }

    // ---- Mapped members ------------------------------------------------------------------------

    /// <summary>An edit writes every member of the body, so a description it leaves out is cleared.</summary>
    [Fact]
    public async Task Update_clears_the_description_the_body_leaves_out()
    {
        var collection = await SeedCollection("Before");

        var updated = await ReadAsync<Collection>(await RootClient.PutAsJsonAsync($"api/collections/{collection.Id}",
            new { id = collection.Id, name = "After" }, Ct));

        Assert.Equal("After", updated.Name);
        await using var db = NewContext();
        Assert.Null((await db.Collections.SingleAsync(x => x.Id == collection.Id, Ct)).Description);
    }

    /// <summary>
    /// An update writes the body's id onto the stored collection as well. EF Core refuses to change a key,
    /// so a body naming another id, or none, is answered with a 500 and changes nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Update_with_a_body_id_other_than_the_route_s_is_a_server_error(bool otherId)
    {
        var collection = await SeedCollection("Keyed");
        object body = otherId ? new { id = Guid.NewGuid(), name = "Rekeyed" } : new { name = "Rekeyed" };

        await AssertProblem(HttpStatusCode.InternalServerError, await RootClient.PutAsJsonAsync($"api/collections/{collection.Id}", body, Ct));

        await using var db = NewContext();
        Assert.Equal("Keyed", (await db.Collections.SingleAsync(x => x.Id == collection.Id, Ct)).Name);
    }

    /// <summary>A create stores every member of the body, its id included.</summary>
    [Fact]
    public async Task Create_stores_every_member_of_the_body()
    {
        var id = Guid.NewGuid();

        await AssertStatus(HttpStatusCode.Created, await RootClient.PostAsJsonAsync("api/collections",
            new { id, name = "Full Collection", description = "Described" }, Ct));

        var stored = await ReadBack(db => db.Collections.SingleAsync(x => x.Id == id, Ct));
        Assert.Equal(("Full Collection", "Described"), (stored.Name, stored.Description));
    }

    private async Task<CollectionEntity> SeedCollection(string name = "Test Collection")
    {
        var collection = TestData.Collection(name);
        await Seed(collection);

        return collection;
    }

    private static string RefusedUrl(string name, Guid id) =>
        $"Article \"{name}\" ({id}) has a url that is not an http or https url. Edit the article to fix or clear its url, then try again.";

    private static MultipartFormDataContent Upload(byte[] file)
    {
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        return new MultipartFormDataContent { { content, "ToUpload", "collection.json" } };
    }
}
