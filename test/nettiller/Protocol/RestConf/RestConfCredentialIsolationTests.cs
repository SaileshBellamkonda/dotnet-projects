// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;
using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Protocol.RestConf;

#pragma warning disable GBNP0003 // the tests exercise the experimental credential members

/// <summary>
/// Tests of the isolation of connections by credential: one handler serves one credential, and nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The pool owns and disposes the exchanges.")]
public sealed class RestConfCredentialIsolationTests : IDisposable
{
	private const string HOST = "device.invalid";

	// The members that the key may leave out. It is empty: the user name is hashed too.
	private static readonly string[] _notSecret = [];

	private readonly TestCertificates _certificates = new();

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose() => _certificates.Dispose();

	private static RestConfContractHarness Harness()
	{
		RestConfContractHarness harness = new(static options => options.AuthenticationMode = RestConfAuthenticationMode.Auto, oneSlot: false);
		harness.Server.Data.Seed("""{"ex:interfaces":{}}""");
		return harness;
	}

	private static DeviceTarget Target(RestConfContractHarness harness, DeviceCredentials credentials) => harness.Target(HOST) with { Credentials = credentials };

	private static async Task GetAsync(RestConfContractHarness harness, DeviceCredentials credentials) =>
		_ = await harness.Client.GetAsync(Target(harness, credentials), new() { Path = "ex:interfaces" }, Token);

	private static int[] Connections(RestConfContractHarness harness) => [.. harness.Server.Received.Select(static request => request.Connection)];

	/// <summary>
	/// Verifies that two tokens use two connections, each with its own token only.
	/// </summary>
	[Fact]
	public async Task TwoTokens_NeverShareAConnection()
	{
		await using RestConfContractHarness harness = Harness();

		await GetAsync(harness, new() { Token = "first-fake" });
		await GetAsync(harness, new() { Token = "second-fake" });
		await GetAsync(harness, new() { Token = "first-fake" });

		Assert.All(harness.Server.Received.GroupBy(static request => request.Connection), static connection => Assert.Single(connection.Select(static request => request.Authorization).Distinct()));
		Assert.Equal(2, Connections(harness).Distinct().Count());
	}

	/// <summary>
	/// Verifies that calls with one credential use one connection.
	/// </summary>
	[Fact]
	public async Task OneCredential_IsServedByOneConnection()
	{
		await using RestConfContractHarness harness = Harness();

		await GetAsync(harness, new("netops", "password-fake"));
		await GetAsync(harness, new("netops", "password-fake"));

		_ = Assert.Single(Connections(harness).Distinct());
	}

	/// <summary>
	/// Verifies that a request with a client certificate does not reuse a connection that was made without it.
	/// </summary>
	[Fact]
	public async Task AClientCertificate_GetsAConnectionOfItsOwn()
	{
		await using RestConfContractHarness harness = Harness();
		System.Security.Cryptography.X509Certificates.X509Certificate2 client = _certificates.Client("netops");

		await GetAsync(harness, new() { Token = "token-fake" });
		await GetAsync(harness, new() { Token = "token-fake", ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = TestCertificates.KeyPem(client) });

		Assert.Equal(2, Connections(harness).Distinct().Count());
	}

	/// <summary>
	/// Verifies that a held lease keeps its connection and its credential, and that another credential has a lease of its own.
	/// </summary>
	[Fact]
	public async Task AHeldLease_KeepsItsCredential()
	{
		await using RestConfContractHarness harness = Harness();
		await using DeviceEndpointLease first = await harness.Client.OpenAsync(Target(harness, new() { Token = "first-fake" }), Token);
		await using DeviceEndpointLease second = await harness.Client.OpenAsync(Target(harness, new() { Token = "second-fake" }), Token);
		int sent = harness.Server.Received.Count;

		_ = await harness.Client.GetAsync(first, new() { Path = "ex:interfaces" }, Token);
		_ = await harness.Client.GetAsync(second, new() { Path = "ex:interfaces" }, Token);
		_ = await harness.Client.GetAsync(first, new() { Path = "ex:interfaces" }, Token);

		RestConfReceived[] requests = [.. harness.Server.Received.Skip(sent)];
		Assert.Equal(["Bearer first-fake", "Bearer second-fake", "Bearer first-fake"], requests.Select(static request => request.Authorization));
		Assert.Equal(requests[0].Connection, requests[2].Connection);
		Assert.NotEqual(requests[0].Connection, requests[1].Connection);
	}

	private static DeviceCredentials Full() => new("netops", "password-fake", "enable-fake", "key-fake", "passphrase-fake")
	{
		Token = "token-fake",
		ClientCertificatePem = "certificate-fake",
		ClientCertificateKeyPem = "certificate-key-fake",
		Additional = new Dictionary<string, string> { ["alpha"] = "one-fake", ["beta"] = "two-fake" },
	};

	/// <summary>
	/// Verifies that every member of the credentials is part of the key, so that a member that is added later cannot be forgotten.
	/// </summary>
	[Fact]
	public void EveryMember_IsPartOfTheKey()
	{
		string key = RestConfCredentialKey.Of(Full());

		Assert.Equal(key, RestConfCredentialKey.Of(Full()));
		Assert.All(typeof(DeviceCredentials).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static member => !_notSecret.Contains(member.Name, StringComparer.Ordinal)), member =>
		{
			object other = member.PropertyType == typeof(string) ? "other-fake"
				: member.PropertyType == typeof(IReadOnlyDictionary<string, string>) ? new Dictionary<string, string> { ["alpha"] = "one-fake" }
				: throw new InvalidOperationException($"The member {member.Name} has a type that this test does not know; decide how the key covers it.");
			foreach (object? value in (object?[])[other, null])
			{
				DeviceCredentials changed = Full() with { };
				member.SetValue(changed, value);
				Assert.True(key != RestConfCredentialKey.Of(changed), $"{member.Name} is not part of the key.");
			}
		});
		Assert.DoesNotContain("fake", key, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that where one member ends and the next begins is part of the key, and that no member is not the same as an empty one.
	/// </summary>
	[Fact]
	public void TheKey_KeepsTheMembersApart()
	{
		string[] keys =
		[
			RestConfCredentialKey.Of(new("ab", "c")),
			RestConfCredentialKey.Of(new("a", "bc")),
			RestConfCredentialKey.Of(new()),
			RestConfCredentialKey.Of(new(string.Empty)),
			RestConfCredentialKey.Of(new() { Additional = new Dictionary<string, string> { ["ab"] = "c" } }),
			RestConfCredentialKey.Of(new() { Additional = new Dictionary<string, string> { ["a"] = "bc" } }),
		];

		Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that an exchange lives while it is held, stays for a while afterwards and is disposed when it has been idle.
	/// </summary>
	[Fact]
	public void AnExchange_IsDisposedWhenItHasBeenIdle()
	{
		ManualTimeProvider time = new();
		using RestConfExchangePool pool = new();
		List<CountingExchange> made = [];
		RestConfExchangeKey key = new("credential", "https://device.invalid", new RestConfOptions());

		IRestConfExchange first = pool.Take(key, time, Make);
		IRestConfExchange second = pool.Take(key, time, Make);
		first.Dispose();
		first.Dispose();
		time.Advance(RestConfExchangePool.IdleTimeout * 2);
		Assert.Equal(0, made[0].Disposals);

		second.Dispose();
		time.Advance(RestConfExchangePool.IdleTimeout / 2);
		pool.Take(key, time, Make).Dispose();
		time.Advance(RestConfExchangePool.IdleTimeout / 2);
		Assert.Equal((1, 0), (made.Count, made[0].Disposals));

		time.Advance(RestConfExchangePool.IdleTimeout);
		Assert.Equal(1, made[0].Disposals);
		pool.Take(key, time, Make).Dispose();
		Assert.Equal(2, made.Count);

		IRestConfExchange Make()
		{
			made.Add(new());
			return made[^1];
		}
	}

	/// <summary>
	/// Verifies that the disposal of the pool disposes what is idle at once, and what is held when it is given back.
	/// </summary>
	[Fact]
	public void TheDisposalOfThePool_EndsItsExchanges()
	{
		RestConfExchangePool pool = new();
		RestConfOptions options = new();
		CountingExchange idle = new();
		CountingExchange held = new();
		pool.Take(new("one", "https://device.invalid", options), TimeProvider.System, () => idle).Dispose();
		IRestConfExchange lent = pool.Take(new("two", "https://device.invalid", options), TimeProvider.System, () => held);

		pool.Dispose();

		Assert.Equal((1, 0), (idle.Disposals, held.Disposals));
		lent.Dispose();
		Assert.Equal(1, held.Disposals);
	}

	/// <summary>
	/// Verifies that the pool keeps no more than its bound: what does not fit is disposed when it is given back.
	/// </summary>
	[Fact]
	public void ThePool_IsBounded()
	{
		using RestConfExchangePool pool = new();
		RestConfOptions options = new();
		List<CountingExchange> made = [];

		for (int index = 0; index <= RestConfExchangePool.MAX_ENTRIES; index++)
		{
			CountingExchange exchange = new();
			made.Add(exchange);
			pool.Take(new($"{index}", "https://device.invalid", options), TimeProvider.System, () => exchange).Dispose();
		}

		Assert.Equal(1, made.Count(static exchange => exchange.Disposals == 1));
	}

	private sealed class CountingExchange : IRestConfExchange
	{
		internal int Disposals { get; private set; }

		public Task<RestConfMessage> SendAsync(RestConfMessage request, CancellationToken cancellationToken) => throw new NotSupportedException();

		public void Dispose() => Disposals++;
	}
}
