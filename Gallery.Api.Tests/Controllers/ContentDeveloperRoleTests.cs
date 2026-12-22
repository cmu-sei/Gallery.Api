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
}
