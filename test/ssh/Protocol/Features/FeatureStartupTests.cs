// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// What a verb refuses, what the start-up check reports and the contract version of a package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureStartupTests
{
	private const string SINK = "policy-audit";

	[Fact]
	[Trait("Case", "TC-FEAT-016")]
	public void Verb_AfterTheContainerIsBuilt_Throws()
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();
		services.MakeReadOnly();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<InvalidOperationException>(() => builder.ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher("late@example.com"))));

		Assert.DoesNotContain("late@example.com", TestHost.Registry(provider).Ciphers.Names);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-017")]
	public void Verb_WithAMissingArgument_ThrowsAtTheCall()
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		builder.ConfigureAlgorithms(static scope =>
		{
			Assert.ThrowsAny<ArgumentException>(() => scope.AddCipher(null!, new FakeCipher("one@example.com")));
			Assert.ThrowsAny<ArgumentException>(() => scope.AddCipher(TestHost.OWNER, null!));
			Assert.ThrowsAny<ArgumentException>(() => scope.RemoveCipher(TestHost.OWNER, null!));
			Assert.ThrowsAny<ArgumentException>(() => scope.AddCipher(TestHost.OWNER, "one@example.com", null!));
		});
	}

	[Fact]
	[Trait("Case", "TC-FEAT-018")]
	public void Start_WithARequiredFeatureMissing_Fails()
	{
		ServiceCollection services = new();
		services.AddSsh().RequireFeature(SshFeatureSeams.AUDIT_SINK, SINK);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-018")]
	public void Start_WithTheRequiredFeatureAddedLater_Succeeds()
	{
		ServiceCollection services = new();
		services.AddSsh()
			.RequireFeature(SshFeatureSeams.AUDIT_SINK, SINK)
			.ConfigureGovernance(scope => scope.AddAuditSink(TestHost.OWNER, SINK, new FakeAuditSink()));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Empty(TestHost.Catalog(provider).OpenProblems);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-019")]
	public void Start_WithThreeMistakes_ReportsThemInOneFailure()
	{
		ServiceCollection services = new();
		services.AddSsh()
			.RequireFeature(SshFeatureSeams.AUDIT_SINK, SINK)
			.ConfigureAlgorithms(scope => scope
				.AddCipher(TestHost.OWNER, new FakeCipher("one@example.com"))
				.AddCipher(TestHost.OTHER_OWNER, new FakeCipher("one@example.com"))
				.AddMac(TestHost.OWNER, new FakeMac("a b")));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		Assert.Equal(3, failure.Failures.Count());
		Assert.Contains(failure.Failures, text => text.Contains(SshFeatureSeams.CIPHER, StringComparison.Ordinal) && text.Contains("one@example.com", StringComparison.Ordinal));
		Assert.Contains(failure.Failures, text => text.Contains(SshFeatureSeams.MAC, StringComparison.Ordinal));
		Assert.Contains(failure.Failures, text => text.Contains(SshFeatureSeams.AUDIT_SINK, StringComparison.Ordinal) && text.Contains(SINK, StringComparison.Ordinal));
	}

	// A name without a domain is one IANA lists (RFC 4251 section 6).
	[Theory]
	[InlineData("tunnel")]
	[InlineData("agent-req")]
	[InlineData("Session")]
	[InlineData("a@b@example.com")]
	[InlineData("@example.com")]
	[InlineData("tunnel@")]
	[Trait("Case", "TC-FWD-038")]
	public void Start_WithAChannelTypeThatIsNeitherListedNorPrivate_Fails(string channelType)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureChannels(channels => channels.AddChannelHandler(TestHost.OWNER, new FakeChannelHandler(channelType)));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		string text = Assert.Single(failure.Failures);
		Assert.Contains(SshFeatureSeams.CHANNEL_HANDLER, text, StringComparison.Ordinal);
		Assert.Contains(channelType, text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("session")]
	[InlineData("x11")]
	[InlineData("direct-tcpip")]
	[InlineData("forwarded-tcpip")]
	[InlineData("agent-connect")]
	[InlineData("tunnel@example.com")]
	[Trait("Case", "TC-FWD-038")]
	public void Start_WithAListedOrPrivateChannelType_Succeeds(string channelType)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureChannels(channels => channels.AddChannelHandler(TestHost.OWNER, new FakeChannelHandler(channelType)));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);
	}

	// A forwarding protocol brings channel types without adding a handler for them.
	[Theory]
	[InlineData("direct-pipe", "forwarded-pipe@example.com", "direct-pipe")]
	[InlineData("direct-pipe@example.com", "forwarded-pipe", "forwarded-pipe")]
	[Trait("Case", "TC-FWD-038")]
	public void Start_WithAForwardingProtocolWhoseChannelTypeNeedsADomain_Fails(string direct, string forwarded, string wrong)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureForwarding(
			scope => scope.AddForwardingProtocol(TestHost.OWNER, new FakeForwardingProtocol("pipe@example.com", direct, forwarded)));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		string text = Assert.Single(failure.Failures);
		Assert.Contains(SshFeatureSeams.FORWARDING_PROTOCOL, text, StringComparison.Ordinal);
		Assert.Contains($"'{wrong}'", text, StringComparison.Ordinal);
	}

	// The count in the start-up log line is asserted with the logging of the libraries, which does not exist yet.
	[Fact]
	[Trait("Case", "TC-FEAT-020")]
	public void Start_WithInformationFindingsOnly_Succeeds()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.RemoveCipher(TestHost.OWNER, "gone@example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Single(TestHost.Catalog(provider).Findings);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-021")]
	public void RequireContract_WithTheLoadedVersion_RecordsNoFinding()
	{
		ServiceCollection services = new();
		SshFeatureOperations.RequireContract(services.AddSsh(), TestHost.OWNER, 1);
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Equal(1, SshContract.Current);
		Assert.Empty(TestHost.Catalog(provider).Findings);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-022")]
	public void RequireContract_WithAnotherVersion_IsOneProblemThatNamesBoth()
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();
		SshFeatureOperations.RequireContract(builder, TestHost.OWNER, 99);
		SshFeatureOperations.RequireContract(builder, TestHost.OWNER, 99);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));

		SshFeatureFinding problem = Assert.Single(TestHost.Catalog(provider).OpenProblems);
		Assert.Equal((SshFeatureSeams.CONTRACT, TestHost.OWNER), (problem.Seam, problem.Owner));
		Assert.Contains("99", problem.Text, StringComparison.Ordinal);
		Assert.Contains("1", problem.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-040")]
	public void Start_AfterEveryCipherIsRemoved_Fails()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static scope =>
		{
			foreach (SshFeatureRecord cipher in SshFeatureRecording.Effective(scope).Where(static record => record.Seam == SshFeatureSeams.CIPHER))
			{
				scope.RemoveCipher(TestHost.OWNER, cipher.Key);
			}
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
		Assert.Empty(TestHost.Registry(provider).Ciphers);
	}
}
