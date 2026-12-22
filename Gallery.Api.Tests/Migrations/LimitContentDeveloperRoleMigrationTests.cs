// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using Gallery.Api.Data.Enumerations;
using Gallery.Api.Data.Models;
using Gallery.Api.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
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

    [Fact]
    public async Task Up_limits_the_seeded_role()
    {
        Assert.Equal(New.Order(), await Cross(Old, revert: false));
    }

    /// <summary>The Roles page can store the same permissions in another order.</summary>
    [Fact]
    public async Task Up_limits_the_seeded_role_whatever_the_order()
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

    [Fact]
    public async Task Down_restores_the_old_permissions()
    {
        Assert.Equal(Old.Order(), await Cross(New, revert: true));
    }

    [Fact]
    public async Task Down_keeps_a_role_an_administrator_changed()
    {
        Assert.Equal(Edited.Order(), await Cross(Edited, revert: true));
    }

    /// <summary>The model's seed matches what the migration writes, so the next migration scaffolds no change.</summary>
    [Fact]
    public void The_seed_has_the_new_permissions()
    {
        var seeded = Db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(SystemRoleEntity))!.GetSeedData()
            .Single(x => (Guid)x[nameof(SystemRoleEntity.Id)] == SystemRoleEntityDefaults.ContentDeveloperRoleId);

        Assert.Equal(New.Order(), ((IEnumerable<SystemPermission>)seeded[nameof(SystemRoleEntity.Permissions)]).Order());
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
