// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Tests of the builder verbs. The end to end test runs the real client over a scripted IOS device and the real Git store, with no database and no engine.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigArchiveBuilderExtensionsTests
{
	private const string SECRET = "Branch-Read-7";

	private const string LOCAL_SECRET = "Branch-Code-1";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task UseGitArchive_CapturingAChangedDeviceTwice_ReportsTheDriftWithoutSecrets()
	{
		// Arrange
		using GitStoreSandbox sandbox = new();
		ManualTimeProvider time = new();
		await using ScriptedConfigTransport transport = new(time, Reply("uplink"), closeAfterReply: false);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddNetTiller()
			.UseCustomProtocol("GoldBull.NetTiller.Management.Archive.Tests", FakeDeviceProtocol.Descriptor, transport)
			.ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
			.UseGitArchive(sandbox.Root);
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		ConfigArchiver archiver = provider.GetRequiredService<ConfigArchiver>();
		ConfigDriftAnalyzer analyzer = provider.GetRequiredService<ConfigDriftAnalyzer>();
		DeviceTarget target = Target();

		// Act
		_ = await archiver.CaptureAsync(client, target, cancellationToken: Ct);
		transport.ConfigurationReply = Reply("uplink to core");
		ConfigArchiveAddResult second = await archiver.CaptureAsync(client, target, cancellationToken: Ct);
		ConfigDriftReport report = await analyzer.ReportAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(ConfigArchiveAddStatus.Added, second.Status);
		ConfigDrift drift = Assert.Single(report.Drifts);
		Assert.Equal(ConfigDriftStatus.Changed, drift.Status);
		Assert.Equal(second.VersionId, drift.CurrentVersionId);
		Assert.Equal((1, 1), (drift.AddedCount, drift.RemovedCount));
		Assert.Equal(time.GetUtcNow(), report.CreatedAt);
		foreach (string written in (string[])[report.ToJson(), report.ToMarkdown()])
		{
			Assert.Contains("description uplink to core", written, StringComparison.Ordinal);
			Assert.DoesNotContain(SECRET, written, StringComparison.Ordinal);
		}

		Assert.Contains("cmdb-100,edge-1,Running,cisco_ios,Changed,1,1,false," + second.VersionId, report.ToCsv(), StringComparison.Ordinal);
	}

	// Without the patterns of the domain the intended file differs from the masked capture, and its value would be in a hunk.
	[Fact]
	public async Task UseArchive_OnAKeyedDomain_MasksIntendedTextWithThePatternsOfThatDomain()
	{
		// Arrange
		const string TEXT = "hostname edge-1\nshared-code " + LOCAL_SECRET;
		InMemoryConfigArchiveStore store = new(4096);
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.SecretLinePatterns.Add("shared-code (.+)"), "branch").UseArchive(store);
		await using ServiceProvider provider = services.BuildServiceProvider();
		_ = await store.AddAsync(
			GitStoreSandbox.Entry(provider.GetRequiredService<ConfigNormalizer>().Normalize(ConfigRedactor.Redact(TEXT, ["shared-code (.+)"]), "cisco_ios")),
			Ct);

		// Act
		ConfigDriftReport report = await provider.GetRequiredKeyedService<ConfigDriftAnalyzer>("branch").ReportAsync(intended: new FixedIntended(TEXT), cancellationToken: Ct);

		// Assert
		Assert.True(report.AgainstIntended);
		Assert.Equal(ConfigDriftStatus.NoChange, Assert.Single(report.Drifts).Status);
		Assert.Same(store, provider.GetRequiredKeyedService<IConfigArchiveStore>("branch"));
		Assert.Null(provider.GetService<IConfigArchiveStore>());
	}

	[Fact]
	public async Task UseArchive_AfterAnotherStore_ReplacesIt()
	{
		// Arrange
		InMemoryConfigArchiveStore last = new(4096);
		ServiceCollection services = new();
		_ = services.AddNetTiller().UseArchive(new InMemoryConfigArchiveStore(4096)).UseArchive(last);

		// Act
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(last, Assert.Single(provider.GetServices<IConfigArchiveStore>()));
		Assert.NotNull(provider.GetService<ConfigArchiver>());
	}

	[Theory]
	[InlineData("key")]
	[InlineData("text")]
	[InlineData("hunks")]
	[InlineData("pattern")]
	public async Task UseArchive_WithAnOptionOutOfRange_FailsWithFixedText(string option)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().UseArchive(new InMemoryConfigArchiveStore(4096), options =>
		{
			switch (option)
			{
				case "key":
					options.HashKey = new byte[] { 1, 2, 3 };
					break;
				case "text":
					options.MaxTextChars = 0;
					break;
				case "hunks":
					options.MaxDriftHunks = -1;
					break;
				default:
					options.UncoveredPlatforms["mikrotik_routeros"] = ["LEAKED("];
					break;
			}
		});
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ConfigArchiver>());

		// Assert
		Assert.DoesNotContain("LEAKED", failure.Message, StringComparison.Ordinal);
		Assert.Contains("ConfigArchiveOptions", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("relative/archive")]
	public void UseGitArchive_WithoutAnAbsoluteDirectory_Throws(string directory)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();

		// Act and Assert
		_ = Assert.Throws<ArgumentException>(() => builder.UseGitArchive(directory));
	}

	private static string Reply(string description) =>
		"Building configuration...\r\n\r\nhostname edge-1\r\nsnmp-server community " + SECRET + " RO\r\ninterface GigabitEthernet0/1\r\n description "
		+ description + "\r\nend\r\n" + ScriptedConfigTransport.PROMPT;

	private static DeviceTarget Target() => new("192.0.2.1", DeviceType: "cisco_ios", Name: "edge-1", DeviceKey: "cmdb-100");

	private sealed class FixedIntended(string text) : IIntendedConfigSource
	{
		public Task<string?> GetAsync(ConfigArchiveEntry current, CancellationToken cancellationToken = default) => Task.FromResult<string?>(text);
	}
}
