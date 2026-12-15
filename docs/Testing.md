Gallery.Api has an automated test suite in the `Gallery.Api.Tests` project. This document covers how to run it, how it is built, and what is specific to Gallery. The suite follows the Crucible API test standard in `agent-docs/api-testing/` of the workspace, which every Crucible API shares. The app-neutral half of the harness is the `Crucible.Common.Testing` package from cmu-sei/crucible-common-dotnet, which the Crucible APIs reference instead of keeping a copy. The standard's `README.md` describes the recorder rule and the isolation model, and `CONVENTIONS.md` says how tests are written. Neither is repeated below.

# Testing

The suite has 973 tests.

The suite uses xUnit v3 and NSubstitute, and runs against a real PostgreSQL instance in a container. Most tests are not isolated unit tests. A typical test sends an HTTP request to the application hosted in process, through the real routes, MVC filters, `ExceptionMiddleware`, claims transformer, authorization handlers, services, mappers and entity event handlers, over a real database. It then asserts on the response, on the database and on what the hubs were sent. Only collaborators that leave the process are replaced.

# Running the tests

```bash
dotnet test Gallery.Api.Tests
```

Docker must be running. The suite starts and disposes its own `postgres:16-alpine` container through Testcontainers, so there is no local database to install or keep in sync. The container starts when the first test asks for a database, so tests that need none still run without Docker.

Filters:

```bash
dotnet test Gallery.Api.Tests --filter-class "*.ExhibitControllerTests"
dotnet run --project Gallery.Api.Tests -- --xunit-diagnostics on    # prints the provider banner
```

The suite runs on Microsoft.Testing.Platform (`"test": { "runner": "Microsoft.Testing.Platform" }` in `global.json`), which xunit.v3 4 requires on the .NET 10 SDK, so test options are xUnit's own (`--filter-class`, `--filter-method`, `--xunit-diagnostics`; see `dotnet test Gallery.Api.Tests --help`) rather than VSTest's `--filter` and `-- xUnit.…` settings. The banner is printed with `dotnet run` because `dotnet test` does not forward the test app's diagnostic messages. Use `--progress off` (not `--no-progress`) to turn off the live progress line.

Never set `diagnosticMessages` in `xunit.runner.json`. If you do, the run hangs after the last test (see the standard's README, "Known pitfalls").

# Coverage

```bash
dotnet test Gallery.Api.Tests --results-directory TestResults/coverage \
  --coverlet --coverlet-output-format cobertura \
  --coverlet-include "[Gallery.Api]*" --coverlet-include "[Gallery.Api.Data]*" \
  --coverlet-exclude "[*.Migrations.PostgreSQL]*" --coverlet-exclude "[*.Tests]*" \
  --coverlet-exclude-by-file "**/.nuget/packages/**/*.cs" --coverlet-exclude-by-file "**/Migrations/**/*.cs" \
  --coverlet-exclude-by-attribute GeneratedCodeAttribute --coverlet-exclude-by-attribute CompilerGeneratedAttribute \
  --coverlet-exclude-by-attribute ExcludeFromCodeCoverageAttribute --coverlet-exclude-by-attribute Obsolete \
  --coverlet-skip-auto-props
```

Coverage comes from `coverlet.MTP`, the Microsoft.Testing.Platform form of coverlet, and is opt-in through `--coverlet`. The include filters keep the figure to `Gallery.Api` and `Gallery.Api.Data` (without them coverlet also instruments third-party assemblies that ship sources), and the rest exclude the `Gallery.Api.Migrations.PostgreSQL` assembly, the test assembly, the `Crucible.Common.EntityEvents` content files and generated code. On the same code this reports the same figure as the VSTest run did (5,551 of 6,821 lines). coverlet's cobertura output lists every class twice, so read `lines-covered` and `lines-valid` on the root element rather than summing the classes. CI does not collect coverage.

# Build settings

- `Gallery.Api.Tests/Directory.Build.props` is the standard's file. It sets `TreatWarningsAsErrors` for the test project only, which makes the xUnit analyzers fail the build (xUnit1051 for a missing `Ct`, xUnit2000, xUnit2029, and so on). NuGet audit and restore warnings (NU1901-NU1904, NU1510) stay warnings. The repository has no root `Directory.Build.props`, so the application projects are not built with warnings as errors. That is how the standard intends it, and they report warnings today: CS1573 in the controllers, CS8981 in two generated migrations and CS8073 in `CollectionService`. The standard's `verify.sh` counts only the test project's own warnings and lists the application projects' warnings as a note (`note: application projects warn (not counted): CS1573 CS8073 CS8981`), so they never fail the check. The test project itself builds with no warning.
- The root `.editorconfig` raises xUnit1004, so `[Fact(Skip = ...)]` fails the build. A test with nothing to assert under some condition uses `Assert.SkipWhen`.
- The repository has no central package management, so the test packages carry their versions as `Version=` attributes in `Gallery.Api.Tests.csproj`. `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.AspNetCore.SignalR.Client` (for the hubs' real-connection tests) and `Testcontainers.PostgreSql` are not referenced here: they come through `Crucible.Common.Testing`, at the versions its release was built and tested with, which can be a later 10.0 patch than `Gallery.Api`'s own ASP.NET Core packages. Its EF Core, Npgsql, xunit and NSubstitute dependencies are floors, so the test project resolves the versions `Gallery.Api` and this project reference.
- The suite runs on Microsoft.Testing.Platform: `global.json` selects it for `dotnet test`, and `UseMicrosoftTestingPlatformRunner` in the project file builds the test app for it. Coverage comes from `coverlet.MTP`; `xunit.runner.visualstudio` and `Microsoft.NET.Test.Sdk` are not referenced (both VSTest only).

# How the harness works

The app-neutral parts are the `Crucible.Common.Testing` package (namespace `Crucible.Common.Testing`, imported by the project file): `CrucibleApiFactory`, the base classes, `PostgresTestDatabase`, `TestSessions` and `AddTestDatabase`, `TestAuthHandler` and `AddTestAuthentication`, `HubRecorder`, `HubHarness`, `RecordingLogger` and `StubHttpMessageHandler`. Its README describes them. Gallery's specifics, in `Gallery.Api.Tests/Support/`:

- **Base classes.** `DatabaseTestBase` provides `Db`, `NewContext()`, `Ct` and `Seed` from the package, and `Mediator`, the session's substituted mediator (`GalleryContextFactory.CreateServices`). `ApiTestBase` derives from the package's `ApiTestBase<GalleryDbContext>`, not from Gallery's `DatabaseTestBase`, so it has the package's members and not `Mediator`: a request's entity events reach the real handlers. The package supplies `Client()` (no identity, so 401), `ReadAsync`, `AssertStatus` and `AssertProblem`; Gallery's `ApiTestBase` adds `Root` (the seeded Administrator role), `RootClient`, `Actor()`, `Client(actor)`, `Factory` and `Fixture`. Gallery has no `ServiceTestBase`. A service that needs options a test chose is constructed directly, as in `UserClaimsServiceTests`.
- **Fixtures.** `AssemblyFixtures.cs` declares `DatabaseFixture` and `GalleryAppFactory` as assembly fixtures. One host serves the whole run.
- **`GalleryAppFactory`** derives from the package's `CrucibleApiFactory<Program>` and uses the run-wide variant with step 1B. `MainHub` and `CiteHub` carry `[Authorize(AuthenticationSchemes = "Bearer")]`, so `AddTestAuthentication` registers `TestAuthHandler` under its own scheme name (the default) and under `Bearer`, replacing the handler of Startup's JWT bearer scheme rather than adding a second one. `Program.Main` runs `InitializeDatabase` with no switch to skip it, so the host is pointed at a throwaway database cloned from the template (`DatabaseFixture.HostSession()`, the package's `PostgresTestDatabase.HostSession`), where migrating is a no-op. `AddTestDatabase<GalleryDbContext>` routes a request to the database of the test that sent it, by its `X-Test-Session` header. `InitializeDatabase` resolves `GalleryDbContext` outside a request, so its argument is `() => HasStarted ? null : DatabaseFixture.HostSession()`: until the host has started, a resolution with no request gets the host database over that session's own services, so the seed's entity events reach a substituted mediator, not the real handlers or the recorders. After startup, such a resolution throws. The base's `CreateHost` builds the one host under a lock, because `WebApplicationFactory.StartServer` takes none and two tests asking for their first client at once would otherwise each run `Program.Main`. `HttpHarnessTests.A_request_never_writes_to_the_host_database` checks that no request reaches the host database.
- **What is replaced.** Token validation (`TestAuthHandler`, under the `Test` and `Bearer` names; it reads `X-Test-User` and `X-Test-Name`, and `X-Test-Scope` in the scope tests; its claim headers stay off, since no test sends one), the `GalleryDbContext` registration (`AddTestDatabase`), `IHubContext<MainHub>` and `IHubContext<CiteHub>` (`Factory.Hub<MainHub>()` and `Factory.Hub<CiteHub>()`, both `HubRecorder`s registered with `AddHubRecorder`), `IHttpClientFactory` (`Factory.OutboundHttp`, which the `CrucibleApiFactory` base registers, and which `SteamfitterService` and the token request would use), and the hosted `XApiBackgroundService`, removed by the base with the other hosted services. Nothing in the host is a substitute.
- **Logs.** The host's log lines go to the output of the test whose request wrote them (the base's per-test log routing); a line no test owns, such as host startup or `InitializeDatabase`, goes to the run's diagnostic messages, which `dotnet run --project Gallery.Api.Tests -- --xunit-diagnostics on` prints (as CI's run does) and a plain `dotnet test` does not.
- **Scopes.** Every identity carries the shipped `Authorization:AuthorizationScope` ("gallery") from `TestAuthHandler`. The scope requirement itself, in the default policy (`AuthorizationPolicyExtensions`) and again in the global MVC `AuthorizeFilter` (`Startup.ConfigureServices`), is tested with `X-Test-Scope` naming another API's scope: `Infrastructure/Extensions/AuthorizationPolicyExtensionTests` for the controllers, and one negotiate test in each hub's connection tests.
- **`TestConfiguration`** turns off `ClaimsTransformation:EnableCaching` only. The IdP role and group lookups need no override: `TestAuthHandler` mints no role or group claims, so they have nothing to read. `UserClaimsServiceTests` drives the token path directly. The shipped provider is already PostgreSQL. xAPI stays unconfigured as shipped (empty `XApiOptions:Username`), so the xAPI routes skip their statements.
- **`TestActor`** mirrors `UserClaimsService.GetPermissionClaims`:
  - `WithSystemPermissions(...)` or `WithRole(id)` sets `User.RoleId`, and `WithAllSystemPermissions()` uses the seeded Administrator role.
  - `OnCollection(collection, permissions | roleId)` and `OnExhibit(exhibit, permissions | roleId)` create a membership whose role is minted for exactly those permissions. With neither, the role is the seeded `Member` (View and Edit).
  - `OnTeam(team, observer)` creates a `TeamUser`. That grants `ParticipateTeam` and `ViewTeam` on the team, `ParticipateExhibit` on its exhibit and `ParticipateCollection` on its collection. An observer also gets `ViewTeam` on every other team of the exhibit.
  - Near misses use `OnNewCollection(permissions)`, `OnNewExhibit(collectionId, permissions)` and `OnNewTeam(exhibitId)`. The minted ids are on `TestActor.NewCollectionIds`, `NewExhibitIds` and `NewTeamIds`.
- **Team gates.** Team-gated routes such as `GET teams/{id}` pass a caller holding the system `ViewExhibits` permission, and otherwise read the team claim. Their allowed cases are a `ViewExhibits` holder, a participant (`OnTeam`) and an observer on a sibling team, who holds exactly `ViewTeam` (`OnTeam(siblingTeam, observer: true)`), and their near miss a participant on a sibling team (`OnNewTeam`).
- **Self-tests.**
  - `DatabaseHarnessTests` probes isolation on the unique `system_roles.name`.
  - `HttpHarnessTests` checks the 401, the 403 for an empty actor, routing, the swagger document and that requests never reach the host database. Its concurrency probes `POST api/system-roles` with one shared name. Role names are uniquely indexed, so two tests sharing a database would collide with a 409.
  - `TestActorTests` checks each actor shape against the real `UserClaimsService`.
- **Hubs and handlers.** Each hub's own `[Authorize]` is tested over a real SignalR connection (`MainHubConnectionTests`, `CiteHubConnectionTests`): an actor connects over WebSockets (the package's `HubConnectionFor`: a `TestServer` WebSocket client carrying the actor's `X-Test-User`/`X-Test-Name` and the test's `X-Test-Session` headers, disposed at teardown) and invokes `Join`, and a negotiate with no identity is a 401. WebSockets because under long polling an invocation has no request carrying `X-Test-Session`. Hub methods are driven with `HubHarness` (`Hubs/`). Entity event handlers are reached over HTTP (`TeamHandlerTests` also drives the team handlers directly, with team users loaded) and read on the recorders by a group a test-owned id names (`Infrastructure/EventHandlers/`). The membership handlers send to `Clients.Groups(name)`. `MembershipHandlerTests` reads those sends with the recorder's `ToGroups(name)`, keyed on a membership id the test created.

# Adding a test

Follow the standard's CONVENTIONS.md section 2. In short:

1. Put the file where the code lives (`Controllers/`, `Services/`, `Hubs/`, `Infrastructure/...`).
2. Derive from `ApiTestBase` for a request or `DatabaseTestBase` for a database only, or use no base class.
3. Seed with `TestData` mothers and `Actor()`.
4. Name the test as a sentence, pass `Ct`, and re-read through `NewContext()`.

Denied cases are near misses (`OnNew*`, or a neighbouring permission), named `<Operation>_is_forbidden_for_a_caller_holding_only_<Permission>` or `..._only_on_another_<resource>`. Defect descriptions and shared fix recipes belong in the workspace's `agent-docs/api-test-bugs/gallery.api.md`, never in the test or this harness document.

A pattern that repeats across routes is one `[Theory]` over a route table (`UnknownIdTests`) with one entry.

For every authorization call site, each permission value it reads has an allowed case whose caller holds exactly that value, never `Root`; for a team gate, that includes an observer on a sibling team, who holds exactly `ViewTeam`. Each tier of a multi-tier gate (system, collection, exhibit, team) has a near miss of its own: a caller holding a neighbouring permission of that tier, or the same value on another resource, refused by that site. The standard's `check-repo.js gates` (run by `verify.sh`) fails any call site that has no allowed case other than `Root` or no near-miss denial. Every gate meets the rule; the two that a characterized defect once kept out (`ArticleController.GetByExhibit` and `ExhibitTeamController.Get` without an id) are fixed and covered.

Where a file needs the same graph in several tests, it has a private seed helper, such as `SeedPostedArticle(canPost)` in `ArticleControllerTests`. It seeds an exhibit, a team whose card allows posting or not, and an article posted on that card, for the exhibit-article gates of create, update and delete.

# Layout

```
Gallery.Api.Tests/
  AssemblyFixtures.cs
  Directory.Build.props, xunit.runner.json
  Controllers/          every controller over HTTP (CollectionRoleController and ExhibitRoleController in
                        MembershipRoleControllerTests, the three permission controllers in PermissionControllerTests);
                        UnknownIdTests is the route table of unknown-id answers
  Hubs/                 MainHub, CiteHub (HubHarness), MainHubConnectionTests, CiteHubConnectionTests (real connections)
  Infrastructure/
    Authorization/      the requirement handlers and AuthorizationService
    EventHandlers/      entity event handlers and their broadcasts, one file per handler file (ArticleHandlerTests,
                        CardHandlerTests, CollectionHandlerTests, ExhibitHandlerTests, TeamHandlerTests,
                        TeamCardHandlerTests, UserArticleHandlerTests, UserHandlerTests), and MembershipHandlerTests
                        for the collection, exhibit and group membership handlers
    Exceptions/         ExceptionMiddleware shapes, malformed bodies and routes, enums
    Extensions/         the default policy's scope (AuthorizationPolicyExtensionTests), ClaimsPrincipalExtensions,
                        StringExtensions (ExtensionTests), InitializeDatabase's seed file over a bare host
                        (DatabaseExtensionsTests)
    JsonConverters/     ItemStatusJsonConverter: color names, legacy names, numbers
  Services/             UserClaimsService: user rows, claims caching (which the host turns off), roles and groups
                        from the token; TeamService: the team list no route reaches
  StartupTests.cs       the SignalR protocol's JSON options, read from the host (no connection receives a broadcast)
  Support/              DatabaseFixture, GalleryContextFactory, GalleryAppFactory, TestConfiguration,
                        DatabaseTestBase, ApiTestBase, TestActor, TestData, ClaimsPrincipalBuilder,
                        AuthorizationHarness, and the three self-test classes; the rest is the
                        Crucible.Common.Testing package
```

# Continuous integration

`.github/workflows/build-and-test.yml` calls the shared `dotnet-test.yaml` workflow in cmu-sei/Crucible-Github-Actions, which reads the test runner from `global.json`. It runs on pull requests and on pushes to `main`. It restores, builds and runs the suite, then greps the `[Gallery.Api.Tests] database provider: PostgreSQL` banner out of the log, and uploads the TRX as `test-results`. Before delivering a change, run `agent-docs/api-testing/verify.sh --app gallery.api <repo>` from the workspace.
