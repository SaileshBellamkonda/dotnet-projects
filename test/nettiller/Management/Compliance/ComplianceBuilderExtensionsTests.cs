// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Management.Compliance;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceBuilderExtensionsTests : IDisposable
{
	private const string ABSENT = """{ "kind": "absent", "literal": "ip http server" }""";

	private readonly string _directory = Directory.CreateTempSubdirectory("nettiller-verbs-").FullName;

	public void Dispose() => Directory.Delete(_directory, recursive: true);

	[Fact]
	public void AddComplianceRulePack_OfAFileAndAStream_RegistersBothPacksUnderTheBuilder()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		string path = Write("branch.json", Pack("branch"));
		using MemoryStream stream = Stream(Pack("core"));

		INetTillerBuilder returned = builder.AddComplianceRulePack(path).AddComplianceRulePack(stream);
		File.Delete(path);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Same(builder, returned);
		Assert.Equal(["branch", "core"], provider.GetKeyedServices<ComplianceRulePack>(null).Select(static pack => pack.Id));
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddComplianceRulePack_OfAKeyedBuilder_KeepsThePackToIt()
	{
		ServiceCollection services = new();
		using MemoryStream stream = Stream(Pack("branch"));
		_ = services.AddNetTiller(static _ => { }, "lab").AddComplianceRulePack(stream);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = Assert.Single(provider.GetKeyedServices<ComplianceRulePack>("lab"));
		Assert.Empty(provider.GetKeyedServices<ComplianceRulePack>(null));
	}

	[Fact]
	public void AddComplianceRulePack_OfOneIdTwice_AddsOnceAndRefusesOtherContent()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		string path = Write("branch.json", Pack("branch"));

		_ = builder.AddComplianceRulePack(path).AddComplianceRulePack(path);
		using MemoryStream other = Stream(Pack("branch", "other"));
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.AddComplianceRulePack(other));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.DoesNotContain("branch", failure.Message, StringComparison.Ordinal);
		_ = Assert.Single(provider.GetKeyedServices<ComplianceRulePack>(null));
	}

	// The literal is no secret by the built-in rules; a pattern of the host's archive options masks it, so the start of the host refuses the pack.
	[Fact]
	public void AddComplianceRulePack_WithAPlatformPatternOfTheHost_FailsAtStart()
	{
		ServiceCollection services = new();
		using MemoryStream stream = Stream(Pack("branch", """{ "kind": "present", "literal": "acme-token 1234abcd" }"""));
		INetTillerBuilder builder = services.AddNetTiller().AddComplianceRulePack(stream);
		_ = services.Configure<ConfigArchiveOptions>(static options => options.UncoveredPlatforms["cisco_ios"] = ["^acme-token (\\S+)"]);
		using ServiceProvider provider = services.BuildServiceProvider();

		InvalidDataException failure = Assert.Throws<InvalidDataException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.DoesNotContain("1234abcd", failure.Message, StringComparison.Ordinal);
		Assert.NotNull(builder);
	}

	[Fact]
	public void AddComplianceRulePack_OfAWrongPackOrPath_Throws()
	{
		INetTillerBuilder builder = new ServiceCollection().AddNetTiller();
		using MemoryStream broken = Stream("{}");

		_ = Assert.Throws<InvalidDataException>(() => builder.AddComplianceRulePack(broken));
		_ = Assert.Throws<ArgumentException>(() => builder.AddComplianceRulePack("branch.json"));
		_ = Assert.Throws<IOException>(() => builder.AddComplianceRulePack(Path.Combine(_directory, "missing.json")));
		_ = Assert.Throws<ArgumentNullException>(() => builder.AddComplianceRulePack((Stream)null!));
		_ = Assert.Throws<ArgumentNullException>(static () => ComplianceBuilderExtensions.AddComplianceRulePack(null!, "/branch.json"));
	}

	[Fact]
	public void AddComplianceScanSink_AddsEachTypeOnce()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();

		_ = builder.AddComplianceScanSink<FirstSink>().AddComplianceScanSink<SecondSink>().AddComplianceScanSink<FirstSink>();
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal([typeof(FirstSink), typeof(SecondSink)], provider.GetKeyedServices<IComplianceScanSink>(null).Select(static sink => sink.GetType()));
	}

	[Fact]
	public async Task AddComplianceJsonFileSink_Twice_WritesIntoTheLastDirectory()
	{
		ServiceCollection services = new();
		string last = Path.Combine(_directory, "last");
		_ = services.AddNetTiller().AddComplianceJsonFileSink(Path.Combine(_directory, "first")).AddComplianceJsonFileSink(last);
		using ServiceProvider provider = services.BuildServiceProvider();

		IComplianceScanSink sink = Assert.Single(provider.GetKeyedServices<IComplianceScanSink>(null));
		await sink.PublishAsync(new ComplianceDeviceReport { DeviceKey = "cmdb-1", Results = [] }, null, "run-1", TestContext.Current.CancellationToken);

		Assert.True(File.Exists(Path.Combine(last, "run-1.json")));
		_ = Assert.Throws<ArgumentException>(() => services.AddNetTiller().AddComplianceJsonFileSink("relative"));
	}

	private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));

	private static string Pack(string id, string check = ABSENT) =>
		$$"""{ "id": "{{id}}", "version": "1.0", "rules": [{{TestRulePacks.Rule("rule", check == "other" ? """{ "kind": "present", "literal": "hostname x" }""" : check)}}] }""";

	private string Write(string name, string json)
	{
		string path = Path.Combine(_directory, name);
		File.WriteAllText(path, json);
		return path;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class FirstSink : IComplianceScanSink
	{
		public Task PublishAsync(ComplianceDeviceReport? deviceReport, ConfigDrift? drift, string idempotencyKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class SecondSink : IComplianceScanSink
	{
		public Task PublishAsync(ComplianceDeviceReport? deviceReport, ConfigDrift? drift, string idempotencyKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
	}
}
