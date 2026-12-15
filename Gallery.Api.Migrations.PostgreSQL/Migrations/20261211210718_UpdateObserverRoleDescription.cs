// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

﻿using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gallery.Api.Migrations.PostgreSQL.Migrations
{
    /// <inheritdoc />
    public partial class UpdateObserverRoleDescription : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Only rows that still have the seeded text, so a description an
            // administrator changed is left alone.
            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can view all Collections and Exhibits, but cannot make any changes.' " +
                "WHERE id = '1da3027e-725d-4753-9455-a836ed9bdb1e' AND description = 'Can View all Exhibit Templates and Exhibits, but cannot make any changes.';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Only rows that still have the seeded text, so a description an
            // administrator changed is left alone.
            migrationBuilder.Sql(
                "UPDATE system_roles SET description = 'Can View all Exhibit Templates and Exhibits, but cannot make any changes.' " +
                "WHERE id = '1da3027e-725d-4753-9455-a836ed9bdb1e' AND description = 'Can view all Collections and Exhibits, but cannot make any changes.';");
        }
    }
}
