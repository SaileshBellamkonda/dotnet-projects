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

	// A value that is not a whole reference is a literal, one that only mentions the marker included.
	[Theory]
	[InlineData("plain")]
	[InlineData("a secret:env:NAME in the middle")]
	[InlineData("Secretive")]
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

	// An unknown scheme, and a reference of each built in scheme that resolves to nothing.
	[Theory]
	[InlineData("secret:vault:marker-reference")]
	[InlineData("secret:env:marker-reference")]
	[InlineData("secret:config:marker-reference")]
	[InlineData("secret:file:marker-reference")]
	[InlineData("secret:env:")]
	[InlineData("secret:marker-reference")]
	public async Task ReadAsync_OfAReferenceThatGivesNoSecret_IsRefusedWithoutNamingIt(string value)
	{
		using ConnectionHost host = Host(value);

		await AssertUnavailableAsync(host);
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

	private static async Task AssertUnavailableAsync(ConnectionHost host)
	{
		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => host.ReadAsync("Password")).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.Equal("crm", exception.ConnectionName);
		string text = exception.ToString();
		Assert.DoesNotContain("marker-reference", text, StringComparison.Ordinal);
		Assert.DoesNotContain("outside", exception.Message, StringComparison.Ordinal);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class VaultResolver : ISecretResolver
	{
		public string Scheme => "vault";

		public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>("vault:" + reference);
	}
}
