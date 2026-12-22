// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>The name rules of RFC 4251 sections 5 and 6, and the names the libraries send.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AlgorithmNameTests
{
	[Theory]
	[InlineData("", "a")]
	[InlineData("a", "")]
	[InlineData("a", "", "b")]
	[Trait("Case", "TC-TRANSPORT-010")]
	public async Task NameList_WithAnEmptyName_IsAProtocolError(params string[] names)
	{
		await using PeerSession session = new();
		_ = session.StartServer();
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(new PeerKexInit { KeyExchange = names });

		await session.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError);
	}

	[Theory]
	[InlineData(1, true)]
	[InlineData(64, true)]
	[InlineData(65, false)]
	[Trait("Case", "TC-TRANSPORT-011")]
	public void NameLength_IsBounded(int length, bool accepted)
	{
		const string DOMAIN = "@example.com";
		string name = length == 1 ? "q" : new string('q', length - DOMAIN.Length) + DOMAIN;

		AssertStarts(scope => scope.AddCipher(TestHost.OWNER, Cipher(name)), accepted);
	}

	[Theory]
	[InlineData("a,b@example.com")]
	[InlineData("a b@example.com")]
	[InlineData("a\tb@example.com")]
	[InlineData("a\u007fb@example.com")]
	[InlineData("é@example.com")]
	[Trait("Case", "TC-TRANSPORT-012")]
	public void NameWithAForbiddenCharacter_StopsTheHost(string name) =>
		AssertStarts(scope => scope.AddCipher(TestHost.OWNER, Cipher(name)), accepted: false);

	[Fact]
	[Trait("Case", "TC-TRANSPORT-012")]
	public void NamesThatDifferInCase_AreTwoAlgorithms()
	{
		using ServiceProvider provider = Host(static scope => scope
			.AddCipher(TestHost.OWNER, Cipher("case@example.com"))
			.AddCipher(TestHost.OWNER, Cipher("CASE@example.com")));

		TestHost.Start(provider);

		Assert.Contains("case@example.com", TestHost.Registry(provider).Ciphers.Names);
		Assert.Contains("CASE@example.com", TestHost.Registry(provider).Ciphers.Names);
	}

	[Theory]
	[InlineData("kex@example.com", true)]
	[InlineData("a@b@example.com", false)]
	[InlineData("@example.com", false)]
	[InlineData("kex@", false)]
	[Trait("Case", "TC-TRANSPORT-013")]
	public void PrivateName_HasOneAtBetweenTwoParts(string name, bool accepted) =>
		AssertStarts(scope => scope.AddKeyExchange(TestHost.OWNER, new ToyKeyExchange(name)), accepted);

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-TRANSPORT-014")]
	[Trait("Category", "Pending")]
	public async Task NamesWithoutADomain_AreRegistered(bool sutIsServer)
	{
		using ServiceProvider provider = Host(static _ => { });
		ISshRegistry registry = TestHost.Registry(provider);
		using EcdsaHostKey hostKey = new();
		SshServerTransportOptions server = PeerSession.ServerOptions();
		server.Registry = registry;
		server.HostKeys = [hostKey];
		SshClientTransportOptions client = PeerSession.ClientOptions();
		client.Registry = registry;
		await using PeerSession session = new();
		_ = sutIsServer ? session.StartServer(server) : session.StartClient(client);
		await session.ExchangeIdentificationAsync();

		PeerDataReader init = new((await session.ReadKexInitAsync()).AsMemory(17));
		List<string> sent = [.. server.Services];

		for (int list = 0; list < 10; list++)
		{
			sent.AddRange(init.ReadNameList());
		}

		string root = RepositoryRoot();
		string[] parameters = await File.ReadAllLinesAsync(Path.Combine(root, "test/architecture/Data/ssh-iana-parameters.txt"), session.Token);
		HashSet<string> registered = [.. parameters.Select(static line => line.Split('\t')[0])];
		string allowList = await File.ReadAllTextAsync(Path.Combine(root, "test/architecture/SshNameRules.cs"), session.Token);

		// The registry writes the ECDH and ECDSA families with a trailing asterisk (RFC 5656 section 10.1).
		Assert.All(
			sent.Where(static name => !name.Contains('@', StringComparison.Ordinal)),
			name => Assert.True(
				registered.Contains(name)
				|| (name.LastIndexOf("-nistp", StringComparison.Ordinal) is var curve and > 0 && registered.Contains($"{name[..curve]}-*"))
				|| allowList.Contains($"\"{name}\"", StringComparison.Ordinal),
				$"'{name}' is not registered and not allow-listed."));
	}

	// A cipher of the contract brings integrity of its own or takes a MAC; without either the host does not start.
	private static PlainCipher Cipher(string name) => new(name) { MacMode = SshCipherMacMode.Separate };

	private static string RepositoryRoot()
	{
		DirectoryInfo? folder = new(AppContext.BaseDirectory);

		while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "dotnet-projects.slnx")))
		{
			folder = folder.Parent;
		}

		return folder?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
	}

	private static ServiceProvider Host(Action<ISshAlgorithmsBuilder> configure)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(configure);

		return services.BuildServiceProvider();
	}

	private static void AssertStarts(Action<ISshAlgorithmsBuilder> configure, bool accepted)
	{
		using ServiceProvider provider = Host(configure);

		if (accepted)
		{
			TestHost.Start(provider);
		}
		else
		{
			Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
		}
	}
}
