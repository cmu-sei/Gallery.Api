// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using Gallery.Api.Data.Models;
using Gallery.Api.Tests.Support;
using Gallery.Api.ViewModels;

namespace Gallery.Api.Tests.Controllers;

/// <summary>The seeded Content Developer role: all of the user's own collections and exhibits, none of anyone else's.</summary>
public class ContentDeveloperRoleTests(DatabaseFixture fixture, GalleryAppFactory factory) : ApiTestBase(fixture, factory)
{
    [Fact]
    public async Task Creates_and_manages_their_own_collection_and_exhibit()
    {
        var client = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync());

        var collection = await ReadAsync<Collection>(await client.PostAsJsonAsync("api/collections", new { name = "Mine", description = "Mine" }, Ct));
        var exhibit = await ReadAsync<Exhibit>(await client.PostAsJsonAsync("api/exhibits", new { collectionId = collection.Id }, Ct));

        await AssertStatus(HttpStatusCode.OK, await client.GetAsync($"api/exhibits/{exhibit.Id}", Ct));
        await AssertStatus(HttpStatusCode.OK, await client.GetAsync($"api/collections/{collection.Id}/memberships", Ct));
        await AssertStatus(HttpStatusCode.NoContent, await client.DeleteAsync($"api/exhibits/{exhibit.Id}", Ct));
        await AssertStatus(HttpStatusCode.NoContent, await client.DeleteAsync($"api/collections/{collection.Id}", Ct));
    }

    [Fact]
    public async Task Cannot_view_or_delete_anyone_elses()
    {
        var owner = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync());
        var collection = await ReadAsync<Collection>(await owner.PostAsJsonAsync("api/collections", new { name = "Theirs", description = "Theirs" }, Ct));
        var exhibit = await ReadAsync<Exhibit>(await owner.PostAsJsonAsync("api/exhibits", new { collectionId = collection.Id }, Ct));
        var client = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync());

        foreach (var route in new[] { $"api/collections/{collection.Id}", $"api/exhibits/{exhibit.Id}" })
        {
            await AssertStatus(HttpStatusCode.Forbidden, await client.GetAsync(route, Ct));
            await AssertStatus(HttpStatusCode.Forbidden, await client.DeleteAsync(route, Ct));
        }
    }

    /// <summary>The caller is on no team, so these lists come from memberships, their own and their group's.</summary>
    [Fact]
    public async Task Lists_what_they_created_and_what_is_shared_with_their_group()
    {
        var group = TestData.Group();
        var shared = TestData.Collection("Shared");
        var theirs = TestData.Collection("Theirs");
        var sharedExhibit = TestData.Exhibit(shared.Id);
        await Seed(group);
        await Seed(shared, theirs);
        await Seed(sharedExhibit, TestData.Exhibit(shared.Id, "Not shared"), TestData.Exhibit(theirs.Id));
        await Seed(TestData.CollectionMembership(shared.Id, null, TestData.MembershipRoles.Observer, group.Id));
        await Seed(TestData.ExhibitMembership(sharedExhibit.Id, null, TestData.MembershipRoles.Observer, group.Id));
        var actor = await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync();
        await Seed(TestData.GroupMembership(group.Id, actor.Id));
        var client = Client(actor);
        var collection = await ReadAsync<Collection>(await client.PostAsJsonAsync("api/collections", new { name = "Mine", description = "Mine" }, Ct));
        var exhibit = await ReadAsync<Exhibit>(await client.PostAsJsonAsync("api/exhibits", new { collectionId = collection.Id }, Ct));

        var collections = await ReadAsync<List<Collection>>(await client.GetAsync("api/collections", Ct));
        var exhibits = await ReadAsync<List<Exhibit>>(await client.GetAsync("api/exhibits", Ct));
        var sharedCollectionExhibits = await ReadAsync<List<Exhibit>>(await client.GetAsync($"api/collections/{shared.Id}/exhibits", Ct));

        Assert.Equal(new[] { collection.Id, shared.Id }.Order(), collections.Select(x => x.Id).Order());
        Assert.Equal(new[] { exhibit.Id, sharedExhibit.Id }.Order(), exhibits.Select(x => x.Id).Order());
        Assert.Equal(sharedExhibit.Id, Assert.Single(sharedCollectionExhibits).Id);
    }

    /// <summary>An exhibit shared without its collection is reached through the collection, which itself stays closed.</summary>
    [Fact]
    public async Task Lists_the_collection_of_an_exhibit_they_manage()
    {
        var collection = TestData.Collection("Theirs");
        collection.Description = "Private notes";
        collection.CreatedBy = Guid.NewGuid();
        var exhibit = TestData.Exhibit(collection.Id);
        await Seed(collection);
        await Seed(exhibit, TestData.Exhibit(collection.Id, "Not shared"));
        var actor = await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync();
        await Seed(TestData.ExhibitMembership(exhibit.Id, actor.Id, TestData.MembershipRoles.Manager));
        var client = Client(actor);

        var collections = await ReadAsync<List<Collection>>(await client.GetAsync("api/collections", Ct));
        var exhibits = await ReadAsync<List<Exhibit>>(await client.GetAsync($"api/collections/{collection.Id}/exhibits", Ct));

        var listed = Assert.Single(collections);
        Assert.Equal(collection.Id, listed.Id);
        Assert.Equal("Theirs", listed.Name);
        Assert.Null(listed.Description);
        Assert.Equal(Guid.Empty, listed.CreatedBy);
        Assert.DoesNotContain(listed.CollectionPermissions, x => x.Contains("ViewCollection"));
        Assert.Equal(exhibit.Id, Assert.Single(exhibits).Id);
        await AssertStatus(HttpStatusCode.Forbidden, await client.GetAsync($"api/collections/{collection.Id}", Ct));
    }

    /// <summary>A place on a team shows an exhibit in the user's own lists, not in the ones the Administration area uses.</summary>
    [Fact]
    public async Task Does_not_list_what_they_only_take_part_in()
    {
        var collection = TestData.Collection();
        var exhibit = TestData.Exhibit(collection.Id);
        var team = TestData.Team(exhibit.Id);
        await Seed(collection);
        await Seed(exhibit);
        await Seed(team);
        var client = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).OnTeam(team).SeedAsync());

        Assert.Empty(await ReadAsync<List<Collection>>(await client.GetAsync("api/collections", Ct)));
        Assert.Empty(await ReadAsync<List<Exhibit>>(await client.GetAsync("api/exhibits", Ct)));
        Assert.Single(await ReadAsync<List<Collection>>(await client.GetAsync("api/my-collections", Ct)));
        Assert.Single(await ReadAsync<List<Exhibit>>(await client.GetAsync("api/my-exhibits", Ct)));
    }

    /// <summary>The routes about one team, which otherwise need a place on it.</summary>
    [Fact]
    public async Task Opens_a_team_of_their_own_exhibit_without_being_on_it()
    {
        var client = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync());
        var other = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync());
        var collection = await ReadAsync<Collection>(await client.PostAsJsonAsync("api/collections", new { name = "Mine", description = "Mine" }, Ct));
        var exhibit = await ReadAsync<Exhibit>(await client.PostAsJsonAsync("api/exhibits", new { collectionId = collection.Id }, Ct));
        var team = TestData.Team(exhibit.Id);
        await Seed(team);
        var viewerActor = await Actor().SeedAsync();
        await Seed(TestData.ExhibitMembership(exhibit.Id, viewerActor.Id, TestData.MembershipRoles.Observer));
        var viewer = Client(viewerActor);

        foreach (var route in new[]
        {
            $"api/teams/{team.Id}",
            $"api/teams/{team.Id}/users",
            $"api/teams/{team.Id}/teamusers",
            $"api/teams/{team.Id}/teamarticles",
            $"api/exhibits/{exhibit.Id}/teams/{team.Id}/teamcards",
            $"api/exhibits/{exhibit.Id}/teams/{team.Id}/cards",
            $"api/exhibits/{exhibit.Id}/teams/{team.Id}/userarticles",
        })
        {
            await AssertStatus(HttpStatusCode.OK, await client.GetAsync(route, Ct));
            await AssertStatus(HttpStatusCode.Forbidden, await other.GetAsync(route, Ct));
            // viewing the exhibit is not enough
            await AssertStatus(HttpStatusCode.Forbidden, await viewer.GetAsync(route, Ct));
        }
    }

    [Fact]
    public async Task Manages_the_collection_an_exhibit_file_creates()
    {
        var client = Client(await Actor().WithRole(SystemRoleEntityDefaults.ContentDeveloperRoleId).SeedAsync());
        var collection = await ReadAsync<Collection>(await client.PostAsJsonAsync("api/collections", new { name = "Mine", description = "Mine" }, Ct));
        var exhibit = await ReadAsync<Exhibit>(await client.PostAsJsonAsync("api/exhibits", new { collectionId = collection.Id }, Ct));
        var file = await client.GetByteArrayAsync($"api/exhibits/{exhibit.Id}/json", Ct);

        var imported = await ReadAsync<Exhibit>(await client.PostAsync("api/exhibits/json", new MultipartFormDataContent { { new ByteArrayContent(file), "ToUpload", "exhibit.json" } }, Ct));

        Assert.NotEqual(collection.Id, imported.CollectionId);
        await AssertStatus(HttpStatusCode.OK, await client.GetAsync($"api/collections/{imported.CollectionId}", Ct));
        await AssertStatus(HttpStatusCode.NoContent, await client.DeleteAsync($"api/collections/{imported.CollectionId}", Ct));
    }
}
