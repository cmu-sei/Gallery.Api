// Copyright 2026 Carnegie Mellon University. All Rights Reserved.
// Released under a MIT (SEI)-style license. See LICENSE.md in the project root for license information.

// gallery.api: the run-wide factory with step 1B (a throwaway host database for InitializeDatabase), the
// Bearer recipe (both hubs name that scheme), the two hubs MainHub and CiteHub as recorders, and the stub
// HTTP handler behind IHttpClientFactory, which is how SteamfitterService reaches Steamfitter and the
// identity provider.

using Gallery.Api.Data;
using Gallery.Api.Hubs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Sdk;

namespace Gallery.Api.Tests.Support;

/// <summary>
/// Hosts <c>Gallery.Api</c> in process over <c>TestServer</c>, so that tests drive the real application:
/// the real <c>Startup</c>, the real middleware chain, the real MVC filters, the real authorization stack
/// and the real claims transformer.
/// </summary>
/// <remarks>
/// <para>
/// One instance serves the whole run, declared in <c>AssemblyFixtures.cs</c>. Everything the application
/// registers as a singleton is therefore shared by every test, which is what
/// <see cref="TestConfiguration"/>'s claims-caching entry and the per-test database routing
/// (<c>AddTestDatabase</c>) exist to deal with. Only three things are not the application's own: token
/// validation (<see cref="TestAuthHandler"/>, installed under the Bearer name the hubs ask for as well), the
/// context registration (<c>AddTestDatabase</c>), and the collaborators that leave the process: the two hub
/// contexts (<c>Hub&lt;MainHub&gt;()</c>, <c>Hub&lt;CiteHub&gt;()</c>) and every outbound HTTP request
/// (<c>OutboundHttp</c>). The base factory removes the hosted services (<c>XApiBackgroundService</c>, which
/// reaches for a database no test owns, among them), answers every outbound request from
/// <c>OutboundHttp</c>, builds the host once, and routes the host's log lines to the output of the test
/// whose request wrote them.
/// </para>
/// <para>
/// <c>Program.CreateWebHostBuilder</c> matches neither convention <c>HostFactoryResolver</c> looks for, so
/// <c>WebApplicationFactory</c> invokes <c>Program.Main</c>, which runs <c>InitializeDatabase</c> with no
/// production switch to skip it. The host is therefore pointed at a throwaway database cloned from the
/// migrated template, where migrating is a no-op and the (empty) shipped seed data changes nothing.
/// </para>
/// </remarks>
public sealed class GalleryAppFactory(IMessageSink diagnostics) : CrucibleApiFactory<Program>(diagnostics)
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        // Production, so the developer exception page stays off and ExceptionMiddleware answers as it
        // does in a deployment: a 500's Title is "A server error occurred." and its Detail the message.
        builder.UseEnvironment("Production");

        // Step 1B: Main's InitializeDatabase needs a real database to migrate and seed.
        builder.UseSetting("Database:Provider", "PostgreSQL");
        builder.UseSetting("ConnectionStrings:PostgreSQL", DatabaseFixture.HostSession().ConnectionString);

        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection(TestConfiguration.Values));

        builder.ConfigureTestServices(services =>
        {
            // MainHub and CiteHub name the Bearer scheme ([Authorize(AuthenticationSchemes = "Bearer")]), so
            // Startup's Bearer scheme gets the test handler as well as the test scheme of its own, which is
            // the default.
            services.AddTestAuthentication(options => options.Schemes.Add(JwtBearerDefaults.AuthenticationScheme));

            // InitializeDatabase resolves the context from a scope of its own, outside any request, where
            // there is no X-Test-Session header to route by. Until the host has started, such a resolution
            // gets the host's own database, over that session's own services, so the seed's entity events
            // never reach the real handlers or a recorder; afterwards it throws, so a stray resolution
            // outside a request still fails loudly.
            services.AddTestDatabase<GalleryDbContext>(() => HasStarted ? null : DatabaseFixture.HostSession());

            services.AddHubRecorder(Hub<MainHub>());
            services.AddHubRecorder(Hub<CiteHub>());
        });
    }
}
