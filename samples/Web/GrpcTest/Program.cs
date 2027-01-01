// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using Grpc.Core;

using Microsoft.AspNetCore.Authentication;

using Log = GoldBull.Core.Logging.Log;

namespace GoldBull.Web.GrpcTest;

/// <summary>
/// Entry point for the gRPC audit logging service, which also serves the search of what it stored.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The entry point of a sample: any failure is logged and ends the run.")]
	[SuppressMessage("Performance", "CA1848:Use the LoggerMessage delegates",
		Justification = "A sample that logs a handful of lines; the delegates would only add code to read.")]
	private static async Task<int> Main(string[] args)
	{
		const string mgmtWebUrl = "https://localhost:52876";

		SLog.Logger = new LoggerConfiguration()
			.Enrich.FromLogContext()
			.WriteTo.Console(
				outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss zzz}: {Level:u3} {SourceContext} => {Message:lj}{NewLine}{Exception}",
				formatProvider: CultureInfo.CurrentCulture
			)
			.CreateBootstrapLogger();

		Serilog.ILogger logger = SLog.Logger.ForContext<Program>();

		WebApplication? mgmtWebApplication = null;
		int exitCode = 0;
		try
		{
			WebApplicationBuilder mgmtWebGrpcBuilder = WebApplication.CreateBuilder(args);
			mgmtWebGrpcBuilder.WebHost.UseUrls(mgmtWebUrl);

			mgmtWebGrpcBuilder.Logging.ClearProviders();

			string appId = mgmtWebGrpcBuilder.Configuration.GetRequiredSection("GlobalConfig:AppId").Get<string>()!;

			IServiceCollection services = mgmtWebGrpcBuilder.Services;

			services.AddSingleton(_ =>
			{
				string? connectionString = mgmtWebGrpcBuilder.Configuration.GetConnectionString("PostgreSQL-16");
				if (string.IsNullOrWhiteSpace(connectionString))
				{
					throw new InvalidOperationException("Connection string not found.");
				}

				return new NpgsqlDataSourceBuilder(connectionString)
					.EnableDynamicJson()
					.Build();
			});

			services.AddLogManagementPostgreSqlInfrastructure();

			// Search: the stores, a sample authentication and authorizer, and the API.
			services.AddLogManagementPostgreSqlQuery();
			services.AddAuthentication(SampleSearchKeyAuthentication.SCHEME)
				.AddScheme<AuthenticationSchemeOptions, SampleSearchKeyAuthentication>(SampleSearchKeyAuthentication.SCHEME, _ => { });
			services.AddScoped<ILogQueryAuthorizer, SampleLogQueryAuthorizer>();
			services.AddLogMgmtApi(new LogMgmtApiOptions(), mgmtWebGrpcBuilder.Environment);

			// Authorization: the interceptor asks the authorizer for each call, and the service stores every entry under the application id the authorizer returns.
			// Without these two lines the service accepts every caller; a host on a trusted network can set GrpcLogApiOptions.AllowAnonymous instead.
			services.AddLogCallAuthorization<ApiKeyLogCallAuthorizer>();
			services.AddGrpc(options => options.Interceptors.Add<LogCallAuthorizationInterceptor>());

			// The client sends the same key with every call; the channel is https, which call credentials require.
			string apiKey = mgmtWebGrpcBuilder.Configuration.GetRequiredSection("GrpcLogApi:ApiKey").Get<string>()!;
			services.AddGrpcClient<Log.LogClient>(a => a.Address = new Uri(mgmtWebUrl))
				.AddCallCredentials((_, metadata) =>
				{
					metadata.Add(ApiKeyLogCallAuthorizer.HeaderName, apiKey);
					return Task.CompletedTask;
				});
			services.AddGrpcLogClientSerilogSink(appId);

			services.AddSerilog((serviceProvider, loggerConfiguration) => loggerConfiguration
					.ReadFrom.Configuration(mgmtWebGrpcBuilder.Configuration)
					.ReadFrom.Services(serviceProvider)
					.WriteTo.Logger(lc =>
					{
						lc.Filter.ByIncludingOnly(Matching.WithProperty<bool>("Audit", a => a));
						foreach (IBatchedLogEventSink sink in serviceProvider.GetServices<IBatchedLogEventSink>())
						{
							lc.WriteTo.Sink(sink, new BatchingOptions
							{
								BatchSizeLimit = 50,
								BufferingTimeLimit = TimeSpan.FromSeconds(10),
								QueueLimit = 1000,
								RetryTimeLimit = TimeSpan.FromMinutes(2)
							});
						}
					})
				);

			mgmtWebApplication = mgmtWebGrpcBuilder.Build();

			mgmtWebApplication.UseRouting();
			mgmtWebApplication.UseAuthentication();
			mgmtWebApplication.UseAuthorization();
			mgmtWebApplication.MapLogMgmtApi();
			mgmtWebApplication.MapGrpcService<GrpcLogApi>();
			mgmtWebApplication.MapGet("/", context =>
			{
				ILoggerFactory loggerFactory = context.RequestServices.GetRequiredService<ILoggerFactory>();
				Microsoft.Extensions.Logging.ILogger auditLogger = loggerFactory.CreateLogger("GrpcAuditLogTest");
				using (auditLogger.AuditScope())
				{
					auditLogger.LogInformation("Important audit action performed by user");
				}
				context.Response.ContentType = "text/plain";
				return context.Response.WriteAsync("Hello World!");
			});

			await mgmtWebApplication.StartAsync().ConfigureAwait(false);

			await mgmtWebApplication.WaitForShutdownAsync().ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			logger.Fatal(ex, "Host terminated unexpectedly");
			exitCode = 1;
		}
		finally
		{
			// Stop first, so that what the host logs while it stops is still written; flush before the container is disposed.
			if (mgmtWebApplication is not null)
			{
				await mgmtWebApplication.StopAsync().ConfigureAwait(false);
			}

			await SLog.CloseAndFlushAsync().ConfigureAwait(false);

			if (mgmtWebApplication is not null)
			{
				await mgmtWebApplication.DisposeAsync().ConfigureAwait(false);
			}
		}

		return exitCode;
	}

	/// <summary>
	/// A sample authorizer: it compares the <c>x-api-key</c> header of the call with the key of the configuration and answers with the application id of the sample.
	/// A real host keeps the key in a secret store, gives each application its own key and derives the identity from it.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the service provider.")]
	private sealed class ApiKeyLogCallAuthorizer(IConfiguration configuration) : ILogCallAuthorizer
	{
		/// <summary>The name of the request header that carries the key.</summary>
		public const string HeaderName = "x-api-key";

		/// <inheritdoc/>
		public ValueTask<LogCallIdentity?> AuthorizeAsync(ServerCallContext context)
		{
			ArgumentNullException.ThrowIfNull(context);

			string? expected = configuration["GrpcLogApi:ApiKey"];
			string? supplied = context.RequestHeaders.GetValue(HeaderName);
			if (string.IsNullOrEmpty(expected)
				|| supplied is null
				|| !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(expected)))
			{
				return ValueTask.FromResult<LogCallIdentity?>(null);
			}

			return ValueTask.FromResult<LogCallIdentity?>(new LogCallIdentity(Guid.Parse(configuration.GetRequiredSection("GlobalConfig:AppId").Value!)));
		}
	}
}
