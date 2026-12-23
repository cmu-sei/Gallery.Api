// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gallery.Api.Migrations.PostgreSQL.Migrations
{
    /// <inheritdoc />
    public partial class LimitContentDeveloperRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Only a role that still has the seeded permissions or description, in any order, so one an administrator
            // changed is left alone.
            migrationBuilder.Sql(
                "UPDATE system_roles SET permissions = ARRAY[0, 4, 10, 12] " +
                "WHERE id = 'd80b73c3-95d7-4468-8650-c62bbd082507' AND NOT all_permissions " +
                "AND permissions @> ARRAY[1, 5, 10, 12, 0, 4, 7] AND permissions <@ ARRAY[1, 5, 10, 12, 0, 4, 7];");

            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can create and manage their own Collections and Exhibits.' " +
                "WHERE id = 'd80b73c3-95d7-4468-8650-c62bbd082507' AND description = 'Can create and manage their own Exhibit Templates and Exhibits.';");

            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can view all Collections and Exhibits, but cannot make any changes.' " +
                "WHERE id = '1da3027e-725d-4753-9455-a836ed9bdb1e' AND description = 'Can View all Exhibit Templates and Exhibits, but cannot make any changes.';");

            // Creators have been Managers of their items only since 1.8.1. Make the creators of older ones Managers,
            // who could reach them only through the role's system permissions. A membership a creator already has is kept.
            foreach (var item in new[] { "collection", "exhibit" })
            {
                migrationBuilder.Sql(
                    $"INSERT INTO {item}_memberships ({item}_id, user_id, role_id) " +
                    $"SELECT i.id, i.created_by, '1a3f26cd-9d99-4b98-b914-12931e786198' " +
                    $"FROM {item}s i JOIN users u ON u.id = i.created_by " +
                    $"WHERE NOT EXISTS (SELECT 1 FROM {item}_memberships m " +
                    $"WHERE m.{item}_id = i.id AND m.user_id = i.created_by);");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The role keeps the permissions it has. A role the upgrade limited can't be told from one an administrator
            // had already limited the same way, and giving that one the old permissions would widen it.
            // The Manager memberships stay too: they can't be told from ones given by hand.
            // Only a description that is still the one the upgrade wrote is put back.
            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can create and manage their own Exhibit Templates and Exhibits.' " +
                "WHERE id = 'd80b73c3-95d7-4468-8650-c62bbd082507' AND description = 'Can create and manage their own Collections and Exhibits.';");

            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can View all Exhibit Templates and Exhibits, but cannot make any changes.' " +
                "WHERE id = '1da3027e-725d-4753-9455-a836ed9bdb1e' AND description = 'Can view all Collections and Exhibits, but cannot make any changes.';");
        }
    }
}
