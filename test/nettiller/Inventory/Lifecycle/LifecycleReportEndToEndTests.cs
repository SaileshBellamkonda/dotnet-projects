// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Core.State;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The report as a host builds it: two inventory files behind a composite and a lifecycle file, registered through the verbs, read back from the container
/// and written in the three formats. Nothing is stubbed but the clock.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LifecycleReportEndToEndTests
{
	// The attribute names are the constants of DeviceInventoryAttributes: manufacturer, model, partNumber and site.
	private const string DATACENTRE_INVENTORY = """
		[
			{ "name": "sw-core-1", "host": "10.0.0.1", "attributes": { "manufacturer": "Cisco", "model": "C9300-48P", "partNumber": "C9300-48P-E", "site": "oslo" } },
			{ "name": "sw-access-1", "host": "10.0.0.2", "attributes": { "manufacturer": "Cisco", "model": "C9200L", "site": "oslo" } },
			{ "name": "fw-edge-1", "host": "10.0.0.3" }
		]
		""";

	private const string BRANCH_INVENTORY = """
		name,host,attributes.manufacturer,attributes.model,attributes.site
		SW-CORE-1,10.9.0.1,Cisco,C9300-48P,oslo
		rtr-branch-1,10.9.0.2,Juniper,MX204,bergen
		""";

	// The last row has a date in another form, so it is skipped and the report says so.
	private const string LIFECYCLE = """
		manufacturer,model,partNumber,endOfSale,endOfSecurityUpdates,endOfSupport,reference
		Cisco,Catalyst 9300,C9300-48P-E,2025-01-31,,2026-01-31,EOL-1
		Cisco,C9200L,,,2026-12-31,2030-12-31,EOL-2
		Juniper,MX204,,,,2031-12-31,
		Cisco,C9500,,,,31/12/2030,
		""";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task BuildAsync_RegisteredFilesBehindAComposite_GivesAReportThatEveryFormatWrites()
	{
		using TempDirectory root = new();
		root.Write("datacentre.json", DATACENTRE_INVENTORY);
		root.Write("branch.csv", BRANCH_INVENTORY);
		root.Write("lifecycle.csv", LIFECYCLE);
		await using ServiceProvider provider = Host(root.Path, "lifecycle.csv");

		LifecycleReport report = await BuildAsync(provider);

		Assert.Equal("fleet", report.InventorySource);
		Assert.Equal(["vendor-dates"], report.LifecycleSources);
		Assert.Equal(
			[
				("fw-edge-1", LifecycleStatus.Unknown),
				("rtr-branch-1", LifecycleStatus.Supported),
				("sw-access-1", LifecycleStatus.ExpiringSoon),
				("sw-core-1", LifecycleStatus.Expired),
			],
			report.Devices.Select(device => (device.Name, device.Lifecycle.Status)).OrderBy(device => device.Name, StringComparer.Ordinal));
		Assert.Equal("EOL-1", report.Devices.Single(device => device.Name == "sw-core-1").Lifecycle.Reference);
		Assert.Equal(new LifecycleStatusCounts { Expired = 1, ExpiringSoon = 1, Supported = 1, Unknown = 1 }, report.Counts);
		Assert.Equal(new InventoryMergeConflict("sw-core-1", "datacentre", "10.0.0.1", "branch", "10.9.0.1"), Assert.Single(report.MergeConflicts));
		Assert.Equal(new SkippedLifecycleRow { Source = "vendor-dates", Reference = "4", Reason = SkippedLifecycleRowReason.InvalidField }, Assert.Single(report.SkippedRows));

		foreach (Func<LifecycleReport, Stream, CancellationToken, Task> write in (Func<LifecycleReport, Stream, CancellationToken, Task>[])
			[LifecycleReportWriter.WriteJsonAsync, LifecycleReportWriter.WriteCsvAsync, LifecycleReportWriter.WriteMarkdownAsync])
		{
			using MemoryStream stream = new();

			await write(report, stream, Ct);

			string text = Encoding.UTF8.GetString(stream.ToArray());
			Assert.Contains("sw-core-1", text, StringComparison.Ordinal);
			Assert.Contains("EOL-1", text, StringComparison.Ordinal);
		}
	}

	/// <summary>A report without its dates would call every device unknown, so a lifecycle file that is refused fails the whole run.</summary>
	[Theory]
	[InlineData("lifecycle.csv", "manufacturer,model,endOfLife\r\nCisco,C9300,2030-01-01\r\n", FileDeviceLifecycleSource.INVALID_FILE_MESSAGE)]
	[InlineData("../outside.csv", "manufacturer,model\r\n", FileDeviceLifecycleSource.FILE_UNAVAILABLE_MESSAGE)]
	public async Task BuildAsync_LifecycleFileThatIsRefused_FailsTheReport(string path, string content, string message)
	{
		using TempDirectory area = new();
		area.Write(Path.Combine("root", "datacentre.json"), "[]");
		area.Write(Path.Combine("root", "branch.csv"), string.Empty);
		area.Write(Path.Combine("root", path), content);
		await using ServiceProvider provider = Host(area.Combine("root"), path);

		Exception exception = await Assert.ThrowsAnyAsync<Exception>(() => BuildAsync(provider));

		Assert.Equal(message, exception.Message);
		Assert.DoesNotContain(area.Path, exception.ToString(), StringComparison.Ordinal);
	}

	private static ServiceProvider Host(string root, string lifecycleFile)
	{
		FileDeviceInventorySource datacentre = new(new DeviceInventoryFileOptions { Root = root, Path = "datacentre.json", Name = "datacentre" });
		FileDeviceInventorySource branch = new(new DeviceInventoryFileOptions { Root = root, Path = "branch.csv", Name = "branch" });
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureState(state => state
			.AddInventorySource(new CompositeDeviceInventorySource("fleet", [datacentre, branch], new CompositeInventoryOptions()))
			.AddLifecycleSource(new FileDeviceLifecycleSource(new DeviceLifecycleFileOptions { Root = root, Path = lifecycleFile, Name = "vendor-dates" })));
		return services.BuildServiceProvider();
	}

	private static Task<LifecycleReport> BuildAsync(ServiceProvider provider)
	{
		IDeviceInventorySource? inventory = provider.GetRequiredService<InventorySourceRegistry>().Find("fleet");
		Assert.NotNull(inventory);
		LifecycleReportBuilder builder = new(new ManualTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero)));
		return builder.BuildAsync(inventory, provider.GetServices<IDeviceLifecycleSource>(), new LifecycleReportOptions(), Ct);
	}
}
