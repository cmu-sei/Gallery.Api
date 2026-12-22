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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only a role that still has the seeded permissions or description, in any order, so one an administrator
            // changed is left alone.
            migrationBuilder.Sql(
                "UPDATE system_roles SET permissions = ARRAY[1, 5, 10, 12, 0, 4, 7] " +
                "WHERE id = 'd80b73c3-95d7-4468-8650-c62bbd082507' AND NOT all_permissions " +
                "AND permissions @> ARRAY[0, 4, 10, 12] AND permissions <@ ARRAY[0, 4, 10, 12];");

            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can create and manage their own Exhibit Templates and Exhibits.' " +
                "WHERE id = 'd80b73c3-95d7-4468-8650-c62bbd082507' AND description = 'Can create and manage their own Collections and Exhibits.';");

            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can View all Exhibit Templates and Exhibits, but cannot make any changes.' " +
                "WHERE id = '1da3027e-725d-4753-9455-a836ed9bdb1e' AND description = 'Can view all Collections and Exhibits, but cannot make any changes.';");
        }
    }
}
