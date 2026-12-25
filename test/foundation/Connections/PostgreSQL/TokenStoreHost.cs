// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Http;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>A host of a worker that keeps its tokens in the database.</summary>
internal sealed class TokenStoreHost : IDisposable
{
	/// <summary>A connection string that nothing listens on.</summary>
	public const string NO_DATABASE = "Host=127.0.0.1;Port=1;Username=nobody;Password=none;Timeout=2";

	public static readonly string KeyA = Convert.ToBase64String([.. Enumerable.Repeat((byte)1, 32)]);
	public static readonly string KeyB = Convert.ToBase64String([.. Enumerable.Repeat((byte)2, 32)]);

	private readonly IHost _host;

	public TokenStoreHost(
		string connectionString,
		string space,
		string key,
		string? previousKey = null,
		Action<IServiceCollection>? before = null,
		Action<IServiceCollection>? after = null,
		bool connections = true)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(settings: null);
		_ = builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Keys:Current"] = key, ["Keys:Previous"] = previousKey });
		before?.Invoke(builder.Services);
		_ = builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
		if (connections)
		{
			_ = builder.Services.AddConnections(builder.Configuration);
		}

		_ = builder.Services.AddPostgreSqlOAuth2TokenStore(options =>
		{
			options.Namespace = space;
			options.EncryptionKey = "secret:config:Keys:Current";
			options.PreviousEncryptionKey = previousKey is null ? null : "secret:config:Keys:Previous";
		});
		after?.Invoke(builder.Services);
		_host = builder.Build();
	}

	public IServiceProvider Services => _host.Services;

	public IOAuth2TokenStore Store => _host.Services.GetRequiredService<IOAuth2TokenStore>();

	public IOAuth2AccessTokenProvider Tokens => _host.Services.GetRequiredService<IOAuth2AccessTokenProvider>();

	public Task StartAsync(CancellationToken cancellationToken) => _host.StartAsync(cancellationToken);

	public void Dispose() => _host.Dispose();

	/// <summary>A token endpoint in memory, which numbers the tokens it gives and keeps the bodies it was sent.</summary>
	internal sealed class TokenEndpoint : HttpMessageHandler
	{
		private readonly List<string> _requests = [];

		public IReadOnlyList<string> Requests
		{
			get
			{
				lock (_requests)
				{
					return [.. _requests];
				}
			}
		}

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string body = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			int number;
			lock (_requests)
			{
				_requests.Add(body);
				number = _requests.Count;
			}

			return new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent(
					string.Create(CultureInfo.InvariantCulture, $$"""{"access_token":"access-{{number}}","token_type":"Bearer","expires_in":3600,"refresh_token":"refresh-{{number}}"}"""),
					Encoding.UTF8,
					"application/json"),
			};
		}
	}
}
