// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using Gallery.Api.Data.Enumerations;
using Gallery.Api.Data.Models;
using Gallery.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gallery.Api.Tests.Migrations;

/// <summary>
/// The <c>LimitContentDeveloperRole</c> migration: it takes the permissions over other people's content away from
/// the seeded Content Developer role, but only where the role still has the old seeded permissions.
/// </summary>
/// <remarks>
/// Each test takes its own database to one side of the migration, sets the role, then crosses the migration.
/// </remarks>
public class LimitContentDeveloperRoleMigrationTests(DatabaseFixture fixture) : DatabaseTestBase(fixture)
{
    private static readonly SystemPermission[] Old = [SystemPermission.ViewCollections, SystemPermission.ViewExhibits, SystemPermission.ViewRoles, SystemPermission.ViewGroups, SystemPermission.CreateCollections, SystemPermission.CreateExhibits, SystemPermission.ManageExhibits];
    private static readonly SystemPermission[] New = [SystemPermission.CreateCollections, SystemPermission.CreateExhibits, SystemPermission.ViewRoles, SystemPermission.ViewGroups];
    private static readonly SystemPermission[] Edited = [.. Old, SystemPermission.ManageUsers];

    /// <summary>The Roles page can store the same permissions in another order.</summary>
    [Fact]
    public async Task Up_limits_the_seeded_role()
    {
        Assert.Equal(New.Order(), await Cross([.. Old.Reverse()], revert: false));
    }

    [Fact]
    public async Task Up_keeps_a_role_an_administrator_added_to()
    {
        Assert.Equal(Edited.Order(), await Cross(Edited, revert: false));
    }

    [Fact]
    public async Task Up_keeps_a_role_an_administrator_removed_from()
    {
        Assert.Equal(Old.Skip(1).Order(), await Cross([.. Old.Skip(1)], revert: false));
    }

    /// <summary>An administrator can have limited or changed the role before the upgrade did, and a rollback must keep that.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Down_keeps_the_role_as_it_is(bool changedByAnAdministrator)
    {
        var permissions = changedByAnAdministrator ? Edited : New;

        Assert.Equal(permissions.Order(), await Cross(permissions, revert: true));
    }

    public static TheoryData<Guid, string, string> Descriptions => new()
    {
        { SystemRoleEntityDefaults.ContentDeveloperRoleId, "Can create and manage their own Exhibit Templates and Exhibits.", "Can create and manage their own Collections and Exhibits." },
        { SystemRoleEntityDefaults.ObserverRoleId, "Can View all Exhibit Templates and Exhibits, but cannot make any changes.", "Can view all Collections and Exhibits, but cannot make any changes." },
    };

    /// <summary>Gallery has no Exhibit Templates, so the two descriptions naming them are corrected.</summary>
    [Theory]
    [MemberData(nameof(Descriptions))]
    public async Task Descriptions_change_both_ways_unless_an_administrator_changed_them(Guid roleId, string old, string corrected)
    {
        Assert.Equal(corrected, await CrossDescription(roleId, old, revert: false));
        Assert.Equal(old, await CrossDescription(roleId, corrected, revert: true));
        Assert.Equal("Our own wording", await CrossDescription(roleId, "Our own wording", revert: false));
        Assert.Equal("Our own wording", await CrossDescription(roleId, "Our own wording", revert: true));
    }

    /// <summary>
    /// The creators of existing collections and exhibits become their Managers. One who already has a membership
    /// keeps it, and a creator who is not a user is skipped.
    /// </summary>
    [Fact]
    public async Task Up_makes_the_creators_of_existing_items_their_managers()
    {
        var creator = TestData.User();
        CollectionEntity Made(string name, Guid by)
        {
            var collection = TestData.Collection(name);
            collection.CreatedBy = by;
            return collection;
        }
        var owned = Made("Owned", creator.Id);
        var shared = Made("Shared", creator.Id);
        var orphan = Made("Orphan", Guid.NewGuid());
        var exhibit = TestData.Exhibit(owned.Id);
        exhibit.CreatedBy = creator.Id;

        await Cross(revert: false, async () =>
        {
            await Seed(creator);
            await Seed(owned, shared, orphan);
            await Seed(exhibit);
            await Seed(TestData.CollectionMembership(shared.Id, creator.Id, TestData.MembershipRoles.Observer));
        });

        var collections = await ReadBack(db => db.CollectionMemberships.AsNoTracking().ToListAsync(Ct));
        Assert.Equal(TestData.MembershipRoles.Manager, Assert.Single(collections, x => x.CollectionId == owned.Id && x.UserId == creator.Id).RoleId);
        Assert.Equal(TestData.MembershipRoles.Observer, Assert.Single(collections, x => x.CollectionId == shared.Id).RoleId);
        Assert.DoesNotContain(collections, x => x.CollectionId == orphan.Id);
        var exhibits = await ReadBack(db => db.ExhibitMemberships.AsNoTracking().ToListAsync(Ct));
        Assert.Equal(TestData.MembershipRoles.Manager, Assert.Single(exhibits, x => x.ExhibitId == exhibit.Id && x.UserId == creator.Id).RoleId);
    }

    private async Task<string> CrossDescription(Guid roleId, string description, bool revert)
    {
        await Cross(revert, () => Db.Database.ExecuteSqlAsync(
            $"UPDATE system_roles SET description = {description} WHERE id = {roleId}", Ct));

        return await ReadBack(db => db.SystemRoles.AsNoTracking().Where(x => x.Id == roleId).Select(x => x.Description).SingleAsync(Ct));
    }

    private async Task<IEnumerable<SystemPermission>> Cross(SystemPermission[] permissions, bool revert)
    {
        var stored = permissions.Select(x => (int)x).ToArray();
        await Cross(revert, () => Db.Database.ExecuteSqlAsync(
            $"UPDATE system_roles SET permissions = {stored} WHERE id = {SystemRoleEntityDefaults.ContentDeveloperRoleId}", Ct));

        return (await ReadBack(db => db.SystemRoles.AsNoTracking()
            .SingleAsync(x => x.Id == SystemRoleEntityDefaults.ContentDeveloperRoleId, Ct))).Permissions.Order();
    }

    /// <summary>Takes the database to one side of the migration, runs <paramref name="arrange"/>, and crosses it.</summary>
    private async Task Cross(bool revert, Func<Task> arrange)
    {
        var migrations = Db.Database.GetMigrations().ToList();
        var target = migrations.Single(x => x.EndsWith("_LimitContentDeveloperRole"));
        var before = migrations[migrations.IndexOf(target) - 1];
        var migrator = Db.GetService<IMigrator>();

        await migrator.MigrateAsync(revert ? target : before, Ct);
        await arrange();
        await migrator.MigrateAsync(revert ? before : target, Ct);
    }
}
