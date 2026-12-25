// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>Tests the values of settings and the <c>secret:{scheme}:{reference}</c> form of them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionSecretsTests : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("connections-");

	private string Root => Path.Combine(_folder.FullName, "root");

	public ConnectionSecretsTests()
	{
		_ = Directory.CreateDirectory(Path.Combine(Root, "sub"));
		File.WriteAllText(Path.Combine(Root, "sub", "password"), "from-file\n");
		File.WriteAllText(Path.Combine(_folder.FullName, "outside"), "outside-the-root");
	}

	public void Dispose() => _folder.Delete(recursive: true);

	// A value that does not start with the marker is a literal, one that only mentions it included.
	[Theory]
	[InlineData("plain")]
	[InlineData("a secret:env:NAME in the middle")]
	[InlineData("Secretive")]
	[InlineData("SECRET:env:NAME")]
	public async Task ReadAsync_OfALiteralValue_ReturnsIt(string value)
	{
		using ConnectionHost host = Host(value);

		Assert.Equal(value, await host.ReadAsync("Password"));
	}

	[Fact]
	public async Task ReadAsync_OfASettingThatIsNotThere_ReturnsNull()
	{
		using ConnectionHost host = Host("plain");

		Assert.Null(await host.ReadAsync("Token"));
	}

	[Fact]
	public async Task ReadAsync_OfAnEnvironmentReference_ReturnsTheVariable()
	{
		string variable = "CONNECTIONS_TEST_" + Guid.NewGuid().ToString("N");
		Environment.SetEnvironmentVariable(variable, "from-environment");
		try
		{
			using ConnectionHost host = Host("secret:env:" + variable);

			Assert.Equal("from-environment", await host.ReadAsync("Password"));
		}
		finally
		{
			Environment.SetEnvironmentVariable(variable, value: null);
		}
	}

	[Fact]
	public async Task ReadAsync_OfAConfigurationReference_ReturnsTheKey()
	{
		using ConnectionHost host = Host("secret:config:Vault:CrmPassword", ("Vault:CrmPassword", "from-configuration"));

		Assert.Equal("from-configuration", await host.ReadAsync("Password"));
	}

	// One trailing line end, as editors and secret mounts leave it, is not part of the secret.
	[Theory]
	[InlineData("value\n", "value")]
	[InlineData("value\r\n", "value")]
	[InlineData("value\n\n", "value\n")]
	[InlineData(" value ", " value ")]
	public async Task ReadAsync_OfAFileReference_ReturnsTheContentWithoutOneLineEnd(string content, string expected)
	{
		await File.WriteAllTextAsync(Path.Combine(Root, "sub", "password"), content, TestContext.Current.CancellationToken);
		using ConnectionHost host = Host("secret:file:sub/password");

		Assert.Equal(expected, await host.ReadAsync("Password"));
	}

	[Fact]
	public async Task ReadAsync_AfterTheSecretChanged_ReturnsTheNewValue()
	{
		using ConnectionHost host = Host("secret:file:sub/password");
		_ = await host.ReadAsync("Password");
		await File.WriteAllTextAsync(Path.Combine(Root, "sub", "password"), "rotated", TestContext.Current.CancellationToken);

		Assert.Equal("rotated", await host.ReadAsync("Password"));
	}

	// An unknown scheme, and a reference of each built in scheme that resolves to nothing. The scheme compares without case.
	[Theory]
	[InlineData("secret:vault:marker-reference", "vault")]
	[InlineData("secret:env:marker-reference", "env")]
	[InlineData("secret:ENV:marker-reference", "env")]
	[InlineData("secret:config:marker-reference", "config")]
	[InlineData("secret:file:marker-reference", "file")]
	[InlineData("secret:file:marker-reference\0", "file")]
	[InlineData("secret:file:sub", "file")]
	public async Task ReadAsync_OfAReferenceThatGivesNoSecret_IsRefusedNamingTheSchemeOnly(string value, string scheme)
	{
		using ConnectionHost host = Host(value);

		ConnectionException exception = await AssertUnavailableAsync(host);

		Assert.Equal(scheme, exception.SecretScheme);
	}

	// A value that starts with the marker was meant as a reference, so a broken one is not sent to a service as it is. Only a text in the place of
	// a scheme that can be one is named: without a second ':' there is no scheme, and what stands there can be the secret.
	[Theory]
	[InlineData("secret:", null)]
	[InlineData("secret:env:", "env")]
	[InlineData("secret:marker-reference", null)]
	[InlineData("secret::marker-reference", null)]
	[InlineData("secret:9lives:marker-reference", "9lives")]
	[InlineData("secret:Marker-reference:x", null)]
	[InlineData("secret:not a scheme:marker-reference", null)]
	[InlineData("secret:abcdefghijklmnopqrstuvwxyz0123456:marker-reference", null)]
	public async Task ReadAsync_OfABrokenReference_IsRefused(string value, string? scheme)
	{
		using ConnectionHost host = Host(value);

		ConnectionException exception = await AssertUnavailableAsync(host);

		Assert.Equal(scheme, exception.SecretScheme);
	}

	[Theory]
	[InlineData(64 * 1024, true)]
	[InlineData((64 * 1024) + 1, false)]
	public async Task ReadAsync_OfALargeFile_TakesAtMost64KiB(int length, bool accepted)
	{
		await File.WriteAllTextAsync(Path.Combine(Root, "sub", "password"), new string('s', length), TestContext.Current.CancellationToken);
		using ConnectionHost host = Host("secret:file:sub/password");

		if (accepted)
		{
			Assert.Equal(length, (await host.ReadAsync("Password"))!.Length);
		}
		else
		{
			_ = await AssertUnavailableAsync(host);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("\n")]
	public async Task ReadAsync_OfAnEmptyFile_IsRefused(string content)
	{
		await File.WriteAllTextAsync(Path.Combine(Root, "sub", "password"), content, TestContext.Current.CancellationToken);
		using ConnectionHost host = Host("secret:file:sub/password");

		_ = await AssertUnavailableAsync(host);
	}

	// The layout of a mounted Kubernetes secret: the file is a link through a linked folder, all of it below the root.
	[Fact]
	public async Task ReadAsync_OfALinkThatStaysBelowTheRoot_FollowsIt()
	{
		try
		{
			_ = Directory.CreateSymbolicLink(Path.Combine(Root, "..data"), "sub");
			_ = File.CreateSymbolicLink(Path.Combine(Root, "mounted"), Path.Combine("..data", "password"));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This system does not let the test create a symbolic link.");
		}

		using ConnectionHost host = Host("secret:file:mounted");

		Assert.Equal("from-file", await host.ReadAsync("Password"));
	}

	// The message of a resolver of the host can quote the reference, so neither it nor its exception goes on.
	[Fact]
	public async Task ReadAsync_WhenAResolverThrows_IsRefusedWithoutItsException()
	{
		using ConnectionHost host = Host("secret:broken:marker-reference", before: static services => services.AddSecretResolver<BrokenResolver>());

		ConnectionException exception = await AssertUnavailableAsync(host);

		Assert.Null(exception.InnerException);
		Assert.Equal("broken", exception.SecretScheme);
	}

	[Fact]
	public async Task ReadAsync_WithAResolverForABuiltInScheme_AsksTheOneOfTheHost()
	{
		using ConnectionHost host = Host("secret:env:PATH", before: static services => services.AddSecretResolver<EnvironmentResolver>());

		Assert.Equal("host:PATH", await host.ReadAsync("Password"));
	}

	[Fact]
	public void Secrets_WithTwoResolversOfOneScheme_AreRefused()
	{
		using ConnectionHost host = Host("plain", before: static services => services.AddSecretResolver<VaultResolver>().AddSecretResolver<OtherVaultResolver>());

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => host.Secrets);

		Assert.Contains("vault", exception.Message, StringComparison.OrdinalIgnoreCase);
	}

	// The reference points at a file that exists, so only the root check stands between it and the content.
	[Theory]
	[InlineData("../outside")]
	[InlineData("sub/../../outside")]
	[InlineData("{absolute}")]
	public async Task ReadAsync_OfAFileOutsideTheRoot_IsRefused(string reference)
	{
		ArgumentNullException.ThrowIfNull(reference);
		string outside = Path.Combine(_folder.FullName, "outside");
		using ConnectionHost host = Host("secret:file:" + reference.Replace("{absolute}", outside, StringComparison.Ordinal));

		await AssertUnavailableAsync(host);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadAsync_OfALinkThatLeavesTheRoot_IsRefused(bool linkedFolder)
	{
		string reference = linkedFolder ? "linked/outside" : "link";
		try
		{
			_ = linkedFolder
				? Directory.CreateSymbolicLink(Path.Combine(Root, "linked"), _folder.FullName)
				: File.CreateSymbolicLink(Path.Combine(Root, "link"), Path.Combine(_folder.FullName, "outside"));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This system does not let the test create a symbolic link.");
		}

		using ConnectionHost host = Host("secret:file:" + reference);

		await AssertUnavailableAsync(host);
	}

	[Fact]
	public async Task ReadAsync_OfAFileReferenceWithoutARoot_IsRefused()
	{
		using ConnectionHost host = new(new Dictionary<string, string?>
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:Password"] = "secret:file:" + Path.Combine(Root, "sub", "password"),
		});

		await AssertUnavailableAsync(host);
	}

	[Fact]
	public async Task ReadRotatingAsync_ReturnsTheCurrentValueThenThePreviousOne()
	{
		using ConnectionHost host = Host(
			"plain",
			("Connections:crm:Auth:ClientSecret", "current"),
			("Connections:crm:Auth:PreviousClientSecret", "secret:config:Vault:Old"),
			("Vault:Old", "previous"));

		Assert.Equal(["current", "previous"], await host.ReadRotatingAsync("Auth:ClientSecret"));
		Assert.Equal(["plain"], await host.ReadRotatingAsync("Password"));
		Assert.Empty(await host.ReadRotatingAsync("Token"));
	}

	[Fact]
	public async Task ReadAsync_OfAReferenceOfAnAddedScheme_AsksItsResolver()
	{
		using ConnectionHost host = Host("secret:vault:crm", before: static services => services.AddSecretResolver<VaultResolver>());

		Assert.Equal("vault:crm", await host.ReadAsync("Password"));
	}

	// A connection "crm" with one password, a file root, and whatever else the test adds.
	private ConnectionHost Host(string password, params (string Key, string Value)[] more) => Host(password, before: null, more);

	private ConnectionHost Host(string password, Action<IServiceCollection>? before, params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> settings = new()
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:Password"] = password,
			["ConnectionSecrets:FileRoot"] = Root,
		};

		foreach ((string key, string value) in more)
		{
			settings[key] = value;
		}

		return new ConnectionHost(settings, before);
	}

	private static async Task<ConnectionException> AssertUnavailableAsync(ConnectionHost host)
	{
		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => host.ReadAsync("Password")).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.Equal("crm", exception.ConnectionName);
		string text = exception.ToString();
		Assert.DoesNotContain("marker-reference", text, StringComparison.Ordinal);
		Assert.DoesNotContain("outside", exception.Message, StringComparison.Ordinal);
		return exception;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class VaultResolver : ISecretResolver
	{
		public string Scheme => "vault";

		public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("vault:" + reference);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class OtherVaultResolver : ISecretResolver
	{
		public string Scheme => "VAULT";

		public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(reference);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class EnvironmentResolver : ISecretResolver
	{
		public string Scheme => "env";

		public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("host:" + reference);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class BrokenResolver : ISecretResolver
	{
		public string Scheme => "broken";

		public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) =>
			throw new InvalidOperationException("No entry for " + reference);
	}
}
