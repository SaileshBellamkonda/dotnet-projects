// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Tests for the effect catalogue a consumer adds as an additional file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConsumerCatalogTests
{
	private const string SOURCE = """
		namespace Vendor
		{
			public sealed class Client
			{
				public string Name { get; set; } = "";

				public void Send(string message) { }

				public T Read<T>() => default!;
			}
		}

		public sealed class Order
		{
			[Effects(EffectKinds.None)]
			public void Run(Vendor.Client client)
			{
				client.Send("x");
			}
		}
		""";

	[Fact]
	public async Task Analyze_NoCatalog_IsQuiet() => Assert.Empty(await AnalyzeAsync(SOURCE));

	[Theory]
	[InlineData("M:Vendor.Client.Send(System.String);Network", "Network")]
	[InlineData("# the vendor\n\n M:Vendor.Client.Send(System.String) ; Network , Database ", "Database, Network")]
	[InlineData("T:Vendor.Client;Process", "Process")]
	[InlineData("M:Vendor.Client.Send(System.String);Network\nT:Vendor.Client;Process", "Network, Process")]
	public async Task Analyze_CatalogEntry_ChangesTheResult(string catalog, string kinds)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(SOURCE, new CatalogFile("/src/EffectCatalog.txt", catalog));

		Finding finding = Assert.Single(findings);
		Assert.Equal($"'Client.Send' has the effect {kinds}, which the declaration on 'Order.Run' does not list", finding.Message);
	}

	[Theory]
	[InlineData("_ = client.Name;", "P:Vendor.Client.Name")]
	[InlineData("_ = client.Read<int>();", "M:Vendor.Client.Read``1")]
	public async Task Analyze_PropertyAndGenericEntries_Match(string statement, string id)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(
			SOURCE.Replace("client.Send(\"x\");", statement, StringComparison.Ordinal),
			new CatalogFile("/src/EffectCatalog.Vendor.txt", id + ";Network"));

		Assert.Equal("GBAG001", Assert.Single(findings).Id);
	}

	[Fact]
	public async Task Analyze_FileOfAnotherName_IsNotACatalog() => Assert.Empty(await AnalyzeAsync(
		SOURCE,
		new CatalogFile("/src/Notes.txt", "T:Vendor.Client;Network")));

	[Theory]
	[InlineData("T:Vendor.Client", "expected 'id;Kind' or 'id;Kind,Kind'")]
	[InlineData("T:Vendor.Client;Network;Database", "expected 'id;Kind' or 'id;Kind,Kind'")]
	[InlineData("Vendor.Client;Network", "'Vendor.Client' is not the documentation comment id of a type, method or property")]
	[InlineData("T:Vendor.Client;Netwrk", "'Netwrk' is not an effect kind")]
	[InlineData("T:Vendor.Client;2", "'2' is not an effect kind")]
	[InlineData("T:Vendor.Client;", "'' is not an effect kind")]
	public async Task Analyze_MalformedLine_IsReportedAndAddsNothing(string line, string reason)
	{
		IReadOnlyList<Finding> findings = await AnalyzeAsync(SOURCE, new CatalogFile("/src/EffectCatalog.txt", "# header\n" + line));

		Assert.Equal(
			new Finding("GBAG002", string.Empty, $"Line 2 of 'EffectCatalog.txt' is not read: {reason}"),
			Assert.Single(findings));
	}

	private static Task<IReadOnlyList<Finding>> AnalyzeAsync(string source, params CatalogFile[] files) =>
		AnalyzerHarness.AnalyzeWithAsync(new EffectAnalyzer(), source, files, [], TestContext.Current.CancellationToken);
}
