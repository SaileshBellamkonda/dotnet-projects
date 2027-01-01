// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text.Encodings.Web;

using GoldBull.OpsRotaPlus.Api;
using GoldBull.OpsRotaPlus.Api.Client;
using GoldBull.OpsRotaPlus.Samples.Database;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Workflow;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Npgsql;

namespace GoldBull.OpsRotaPlus.ApiClientCli;

/// <summary>The real API on a database of its own, with one token, one person on call and nothing else.</summary>
internal sealed class ApiFixture : IAsyncDisposable
{
	public const string TOKEN = "the-token-of-the-test";

	private readonly WebApplication _app;

	private readonly SampleDatabase _database;

	private ApiFixture(WebApplication app, SampleDatabase database, string url)
	{
		_app = app;
		_database = database;
		Url = url;
	}

	public string Url { get; }

	public static async Task<ApiFixture> StartAsync(CancellationToken cancellationToken)
	{
		SampleDatabase database = await SampleDatabase.OpenAsync(
			connectionString: null, [SampleSchema.Core, SampleSchema.OpsRotaPlus, SampleSchema.Workflow], cancellationToken);

		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		IServiceCollection services = builder.Services;
		services.AddNpgsqlDataSource(database.ConnectionString);
		services.AddOpsRotaPlusPostgreSQL();
		services.AddPostgreSqlWorkflowStore(static store => store.HubName = "cli");
		services.AddWorkflowClient();
		services.AddOpsRotaPlusAlertService();
		services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, TokenHandler>("Test", static _ => { });
		services.AddOpsRotaPlusApi(new OpsRotaPlusApiOptions());

		WebApplication app = builder.Build();
		app.UseAuthentication();
		app.UseAuthorization();
		app.MapOpsRotaPlusApi();

		await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
		{
			await SeedAsync(scope.ServiceProvider.GetRequiredService<IOpsRotaPlusDataOperations>(), cancellationToken);
		}

		await app.StartAsync(cancellationToken);
		string url = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
		return new ApiFixture(app, database, url);
	}

	public async ValueTask DisposeAsync()
	{
		await _app.DisposeAsync();
		await _database.DisposeAsync();
	}

	private static async Task SeedAsync(IOpsRotaPlusDataOperations data, CancellationToken cancellationToken)
	{
		Guid user = await data.CreateUserAsync(
			new UserCreateRequest { UserId = "asha", FullName = "Asha Rao", Email = "asha@example.invalid" }, cancellationToken);
		Guid queue = await data.CreateAssignmentGroupAsync(
			new AssignmentGroupCreateRequest { GroupId = "platform", GroupName = "Platform on call" }, cancellationToken);
		await data.CreateShiftRosterAsync(
			new ShiftRosterCreateRequest
			{
				AssignmentGroupId = queue,
				UserId = user,
				StartTime = DateTime.UtcNow.AddHours(-1),
				EndTime = DateTime.UtcNow.AddHours(8),
			},
			cancellationToken);
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the authentication handler provider.")]
	private sealed class TokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		protected override Task<AuthenticateResult> HandleAuthenticateAsync()
		{
			if (Request.Headers.Authorization != $"Bearer {TOKEN}")
			{
				return Task.FromResult(AuthenticateResult.NoResult());
			}

			ClaimsIdentity identity = new(
				[new Claim("sub", "asha"), new Claim("scope", string.Join(' ', OpsRotaPlusApiPolicyNames.All))], Scheme.Name);

			return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
		}
	}
}
