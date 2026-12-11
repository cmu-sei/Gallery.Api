// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using Gallery.Api.Data.Models;
using Gallery.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gallery.Api.Tests.Migrations;

/// <summary>
/// The <c>UpdateContentDeveloperRoleDescription</c> and <c>UpdateObserverRoleDescription</c> migrations: each
/// corrects one seeded system role description, but only where the row still has the old seeded text.
/// </summary>
/// <remarks>
/// Each test takes its own database to one side of the migration, sets the description, then crosses the
/// migration.
/// </remarks>
public class SystemRoleDescriptionMigrationTests(DatabaseFixture fixture) : DatabaseTestBase(fixture)
{
    private const string Edited = "Our own wording";

    private sealed record Change(string Migration, Guid RoleId, string Old, string New);

    private static readonly Dictionary<string, Change> Changes = new()
    {
        ["Content Developer"] = new(
            "UpdateContentDeveloperRoleDescription",
            SystemRoleEntityDefaults.ContentDeveloperRoleId,
            "Can create and manage their own Exhibit Templates and Exhibits.",
            "Can create Collections and Exhibits, view all Collections and Exhibits, and manage all Exhibits."),
        ["Observer"] = new(
            "UpdateObserverRoleDescription",
            SystemRoleEntityDefaults.ObserverRoleId,
            "Can View all Exhibit Templates and Exhibits, but cannot make any changes.",
            "Can view all Collections and Exhibits, but cannot make any changes."),
    };

    public static TheoryData<string> Roles => new(Changes.Keys);

    [Theory]
    [MemberData(nameof(Roles))]
    public async Task Up_replaces_the_old_seeded_description(string role)
    {
        var change = Changes[role];
        Assert.Equal(change.New, await Run(change, change.Old, revert: false));
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public async Task Up_keeps_a_description_an_administrator_changed(string role)
    {
        Assert.Equal(Edited, await Run(Changes[role], Edited, revert: false));
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public async Task Down_restores_the_old_seeded_description(string role)
    {
        var change = Changes[role];
        Assert.Equal(change.Old, await Run(change, change.New, revert: true));
    }

    [Theory]
    [MemberData(nameof(Roles))]
    public async Task Down_keeps_a_description_an_administrator_changed(string role)
    {
        Assert.Equal(Edited, await Run(Changes[role], Edited, revert: true));
    }

    /// <summary>The model's seed matches what the migration writes, so the next migration scaffolds no change.</summary>
    [Theory]
    [MemberData(nameof(Roles))]
    public void The_seed_uses_the_new_description(string role)
    {
        var change = Changes[role];
        var seeded = Db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SystemRoleEntity))!.GetSeedData()
            .Single(x => (Guid)x[nameof(SystemRoleEntity.Id)] == change.RoleId);

        Assert.Equal(change.New, seeded[nameof(SystemRoleEntity.Description)]);
    }

    /// <summary>
    /// Takes the database to one side of <paramref name="change"/>'s migration, sets the role's description,
    /// crosses the migration, and returns the description it ends with.
    /// </summary>
    private async Task<string> Run(Change change, string description, bool revert)
    {
        var migrations = Db.Database.GetMigrations().ToList();
        var target = migrations.Single(x => x.EndsWith("_" + change.Migration));
        var before = migrations[migrations.IndexOf(target) - 1];
        var migrator = Db.GetService<IMigrator>();

        await migrator.MigrateAsync(revert ? target : before, Ct);
        await Db.Database.ExecuteSqlAsync(
            $"UPDATE system_roles SET description = {description} WHERE id = {change.RoleId}", Ct);
        await migrator.MigrateAsync(revert ? before : target, Ct);

        return await ReadBack(db => db.SystemRoles.AsNoTracking()
            .Where(x => x.Id == change.RoleId)
            .Select(x => x.Description)
            .SingleAsync(Ct));
    }
}
