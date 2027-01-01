// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;

using GoldBull.LogMgmt.Api.Export;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.LogMgmt.Api;

/// <summary>
/// The API in memory with fake stores. A request names its caller in test headers: the subject, the scopes and the
/// applications the authorizer of the test allows.
/// </summary>
internal sealed class LogApiHost : IAsyncDisposable
{
	public const string SUBJECT_HEADER = "X-Test-Subject";

	/// <summary>A subject that signs the caller in without any claim that names them.</summary>
	public const string NO_NAME = "-";
	public const string SCOPE_HEADER = "X-Test-Scopes";
	public const string APPLICATIONS_HEADER = "X-Test-Applications";

	public static readonly Guid FirstApplication = Guid.Parse("11111111-2222-3333-4444-555555555555");
	public static readonly Guid SecondApplication = Guid.Parse("22222222-2222-3333-4444-555555555555");
	public static readonly DateTimeOffset Start = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

	private readonly WebApplication _application;

	private LogApiHost(WebApplication application, FakeLogQueryRepository repository, FakeLogQueryAuditStore audits)
	{
		_application = application;
		Repository = repository;
		Audits = audits;
	}

	public FakeLogQueryRepository Repository { get; }

	public FakeLogQueryAuditStore Audits { get; }

	public FakeLogRetentionStore Retention => (FakeLogRetentionStore)_application.Services.GetRequiredService<ILogRetentionStore>();

	public static async Task<LogApiHost> StartAsync(
		Action<LogMgmtApiOptions>? configure = null,
		bool registerAuthorizer = true,
		string environment = "Production",
		bool registerRetention = true,
		bool registerExport = false)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
		builder.WebHost.UseTestServer();
		builder.Logging.ClearProviders();
		FakeLogQueryRepository repository = new();
		FakeLogQueryAuditStore audits = new();
		builder.Services.AddSingleton<ILogQueryRepository>(repository);
		builder.Services.AddSingleton<ILogQueryAuditStore>(audits);
		if (registerRetention)
		{
			builder.Services.AddSingleton<ILogRetentionStore>(new FakeLogRetentionStore());
		}

		if (registerExport)
		{
			builder.Services.AddSingleton<ILogExportStore>(new FakeLogExportStore());
			builder.Services.AddSingleton<ILogExporter>(new FakeLogExporter());
		}

		if (registerAuthorizer)
		{
			builder.Services.AddScoped<ILogQueryAuthorizer, HeaderAuthorizer>();
		}

		builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>("Test", _ => { });
		LogMgmtApiOptions options = new();
		configure?.Invoke(options);
		if (registerExport && options.Exports.Destinations.Count == 0)
		{
			options.Exports.Destinations["siem"] = new LogExportDestination { Url = new Uri("https://collector.example/v1/logs") };
		}

		builder.Services.AddLogMgmtApi(options, builder.Environment);
		WebApplication application = builder.Build();
		try
		{
			application.MapLogMgmtApi();
			await application.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
		catch
		{
			await application.DisposeAsync().ConfigureAwait(true);
			throw;
		}

		return new LogApiHost(application, repository, audits);
	}

	public FakeLogExportStore Exports => (FakeLogExportStore)_application.Services.GetRequiredService<ILogExportStore>();

	public FakeLogExporter Exporter => (FakeLogExporter)_application.Services.GetRequiredService<ILogExporter>();

	/// <summary>A client of a caller; without a subject the caller is anonymous.</summary>
	public HttpClient Client(string? subject = "alice", string scopes = LogMgmtApiPolicyNames.READ, params Guid[] applications)
	{
		HttpClient client = _application.GetTestClient();
		if (subject is not null)
		{
			client.DefaultRequestHeaders.Add(SUBJECT_HEADER, subject);
			client.DefaultRequestHeaders.Add(SCOPE_HEADER, scopes);
			client.DefaultRequestHeaders.Add(APPLICATIONS_HEADER, applications.Length == 0 ? "none" : string.Join(',', applications));
		}

		return client;
	}

	/// <summary>Adds an entry that many seconds after <see cref="Start"/>.</summary>
	public LogRecord Add(string message, int second, string? exception = null, Guid? application = null, params (string Key, string Value)[] properties)
	{
		LogRecord record = new()
		{
			Id = new Guid(second + 1, 0, 0, new byte[8]),
			ApplicationId = application ?? FirstApplication,
			Timestamp = Start.AddSeconds(second),
			Level = "Information",
			Message = message,
			Exception = exception,
		};
		foreach ((string key, string value) in properties)
		{
			record.Properties[key] = value;
		}

		Repository.Records.Add(record);

		return record;
	}

	public async ValueTask DisposeAsync() => await _application.DisposeAsync().ConfigureAwait(true);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
	private sealed class HeaderAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		protected override Task<AuthenticateResult> HandleAuthenticateAsync()
		{
			if (!Request.Headers.TryGetValue(SUBJECT_HEADER, out Microsoft.Extensions.Primitives.StringValues subject))
			{
				return Task.FromResult(AuthenticateResult.NoResult());
			}

			ClaimsIdentity identity = new(
				[
					new Claim(subject.ToString() == NO_NAME ? "unnamed" : "sub", subject.ToString()),
					new Claim("scope", Request.Headers[SCOPE_HEADER].ToString()),
					new Claim("applications", Request.Headers[APPLICATIONS_HEADER].ToString()),
				],
				Scheme.Name);

			return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
	private sealed class HeaderAuthorizer : ILogQueryAuthorizer
	{
		public Task<LogQueryAccess> GetAccessAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default)
		{
			string applications = caller.FindFirst("applications")?.Value ?? "none";

			return Task.FromResult(applications switch
			{
				"none" => LogQueryAccess.None,
				"all" => LogQueryAccess.All,
				_ => LogQueryAccess.To(applications.Split(',').Select(Guid.Parse)),
			});
		}
	}
}
