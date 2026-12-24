// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>What a client and a server of one name in one container share, and what a second add may not do quietly.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureRoleTests
{
	private const string NAME = "role@example.com";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-051")]
	public void Extensions_OfTheClientAndOfTheServer_StayApart(bool clientFirst)
	{
		FakeExtension client = new(NAME);
		FakeExtension server = new(NAME);
		using ServiceProvider provider = Both(
			clientFirst,
			builder => builder.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, client)),
			builder => builder.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, server)));

		TestHost.Start(provider);

		Assert.Same(client, Assert.Single(Extensions(provider, SshBuilderRole.Client)));
		Assert.Same(server, Assert.Single(Extensions(provider, SshBuilderRole.Server)));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-051")]
	public void Extension_OfOneSideOnly_IsNotTheOthers(bool ofTheClient)
	{
		ServiceCollection services = new();
		SshBuilderRole role = ofTheClient ? SshBuilderRole.Client : SshBuilderRole.Server;
		new RoleBuilder(services.AddSsh(), role).ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, new FakeExtension(NAME)));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(Extensions(provider, role));
		Assert.Empty(Extensions(provider, ofTheClient ? SshBuilderRole.Server : SshBuilderRole.Client));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-052")]
	public void Extension_AddedForBoth_ReachesBoth_AndRemovingOneSidesItemKeepsTheOthers()
	{
		ServiceCollection services = new();
		ISshBuilder both = services.AddSsh();
		RoleBuilder client = new(both, SshBuilderRole.Client);
		RoleBuilder server = new(both, SshBuilderRole.Server);
		FakeExtension shared = new(NAME);
		both.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, shared));
		client.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, new FakeExtension("client@example.com")));
		server.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, new FakeExtension("server@example.com")));
		client.ConfigureTransport(transport => transport.RemoveExtension(TestHost.OWNER, "client@example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Equal([NAME], Extensions(provider, SshBuilderRole.Client).Select(static extension => extension.Name));
		Assert.Equal([NAME, "server@example.com"], Extensions(provider, SshBuilderRole.Server).Select(static extension => extension.Name));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-053")]
	public void AnotherItemFromTheOtherSide_OfASeamBothShare_StopsTheHost(bool clientFirst)
	{
		using ServiceProvider provider = Both(
			clientFirst,
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddCipher(TestHost.OWNER, new FakeCipher(NAME))),
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddCipher(TestHost.OWNER, new FakeCipher(NAME))));

		AssertRefused(provider, SshFeatureSeams.CIPHER);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-053")]
	public void AnotherExtension_ForBothSidesAndForOne_StopsTheHost(bool sharedFirst)
	{
		ServiceCollection services = new();
		ISshBuilder both = services.AddSsh();
		RoleBuilder server = new(both, SshBuilderRole.Server);

		foreach (ISshBuilder builder in sharedFirst ? [both, server] : (ISshBuilder[])[server, both])
		{
			builder.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, new FakeExtension(NAME)));
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRefused(provider, SshFeatureSeams.EXTENSION);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-053")]
	public void AnotherInstanceOrFactory_OfTheSameName_StopsTheHost()
	{
		Func<IServiceProvider, ISshExtension> first = static _ => new FakeExtension(NAME);
		Func<IServiceProvider, ISshExtension> second = static _ => new FakeExtension(NAME);

		foreach (Action<ISshTransportBuilder> adds in (Action<ISshTransportBuilder>[])[
			transport => transport.AddExtension(TestHost.OWNER, new FakeExtension(NAME)).AddExtension(TestHost.OWNER, new FakeExtension(NAME)),
			transport => transport.AddExtension(TestHost.OWNER, NAME, first).AddExtension(TestHost.OWNER, NAME, second),
			transport => transport.AddExtension(TestHost.OWNER, new FakeExtension(NAME)).AddExtension(TestHost.OWNER, NAME, first),
			transport => transport.AddExtension(TestHost.OWNER, NAME, first).AddExtension(TestHost.OWNER, new FakeExtension(NAME)),
			transport => transport.AddExtension(TestHost.OWNER, NAME, Of<int>()).AddExtension(TestHost.OWNER, NAME, Of<string>())])
		{
			ServiceCollection services = new();
			services.AddSsh().ConfigureTransport(adds);
			using ServiceProvider provider = services.BuildServiceProvider();

			AssertRefused(provider, SshFeatureSeams.EXTENSION);
		}
	}

	[Fact]
	[Trait("Case", "TC-FEAT-053")]
	public void TheSameItemOrFactoryAgain_ChangesNothingQuietly()
	{
		FakeCipher cipher = new(NAME);
		Func<IServiceProvider, ISshExtension> factory = static _ => new FakeExtension(NAME);
		using ServiceProvider provider = Both(
			clientFirst: true,
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddCipher(TestHost.OWNER, cipher))
				.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, NAME, factory)),
			builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddCipher(TestHost.OWNER, cipher))
				.ConfigureTransport(transport => transport.AddExtension(TestHost.OWNER, NAME, factory)));

		TestHost.Start(provider);

		Assert.Empty(TestHost.Catalog(provider).OpenProblems);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-054")]
	public void EqualItemsOfTheLibrary_ChangeNothingQuietly()
	{
		ServiceCollection services = new();
		services.AddSsh()
			.ConfigureAlgorithms(static algorithms => algorithms
				.RemoveKeyType(TestHost.OWNER, "ssh-rsa")
				.AddKeyType(TestHost.OWNER, new SshRsaKeyType(2048))
				.AddKeyType(TestHost.OWNER, new SshRsaKeyType(2048))
				.RemoveCompression(TestHost.OWNER, "none")
				.AddCompression(TestHost.OWNER, new SshNoCompression())
				.AddCompression(TestHost.OWNER, new SshNoCompression()))
			.ConfigureTransport(static transport => transport
				.AddExtension(TestHost.OWNER, new SshDelayCompression(["none"], ["none"]))
				.AddExtension(TestHost.OWNER, new SshDelayCompression(["none"], ["none"])));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Empty(TestHost.Catalog(provider).OpenProblems);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-054")]
	public void ItemsOfTheLibrary_WithOtherSettings_StopTheHost()
	{
		ServiceCollection keys = new();
		keys.AddSsh().ConfigureAlgorithms(static algorithms => algorithms
			.RemoveKeyType(TestHost.OWNER, "ssh-rsa")
			.AddKeyType(TestHost.OWNER, new SshRsaKeyType(2048))
			.AddKeyType(TestHost.OWNER, new SshRsaKeyType(1024)));
		using ServiceProvider weaker = keys.BuildServiceProvider();

		AssertRefused(weaker, SshFeatureSeams.KEY_TYPE, "ssh-rsa");

		ServiceCollection services = new();
		services.AddSsh().ConfigureTransport(static transport => transport
			.AddExtension(TestHost.OWNER, new SshDelayCompression(["none"], ["none"]))
			.AddExtension(TestHost.OWNER, new SshDelayCompression(["zlib", "none"], ["none"])));
		using ServiceProvider provider = services.BuildServiceProvider();

		AssertRefused(provider, SshFeatureSeams.EXTENSION, "delay-compression");
	}

	private static IEnumerable<ISshExtension> Extensions(ServiceProvider provider, SshBuilderRole role) =>
		provider.GetSshHandlers<ISshExtension>(null, role);

	// One lambda in the source, but what it makes may follow the type argument.
	private static Func<IServiceProvider, ISshExtension> Of<T>() => static _ => new FakeExtension(NAME);

	private static void AssertRefused(ServiceProvider provider, string seam, string key = NAME)
	{
		Assert.ThrowsAny<OptionsValidationException>(() => TestHost.Start(provider));
		Assert.Contains(TestHost.Catalog(provider).OpenProblems, finding => finding.Seam == seam && finding.Key == key);
	}

	private static ServiceProvider Both(bool clientFirst, Action<ISshBuilder> client, Action<ISshBuilder> server)
	{
		ServiceCollection services = new();
		ISshBuilder both = services.AddSsh();
		(SshBuilderRole Role, Action<ISshBuilder> Configure)[] sides =
			[(SshBuilderRole.Client, client), (SshBuilderRole.Server, server)];

		foreach ((SshBuilderRole role, Action<ISshBuilder> configure) in clientFirst ? sides : [sides[1], sides[0]])
		{
			configure(new RoleBuilder(both, role));
		}

		return services.BuildServiceProvider();
	}
}
