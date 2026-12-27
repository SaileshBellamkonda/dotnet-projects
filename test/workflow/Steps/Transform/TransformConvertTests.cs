// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Xml.Linq;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>Tests of <c>Transform/Convert</c>: it reads as <c>Transform/Parse</c> does and writes as <c>Transform/Format</c> does.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransformConvertTests
{
	[Fact]
	public async Task Convert_CsvToJsonAndBack_KeepsTheContent()
	{
		using TransformStepsHost host = new();
		const string CSV = "a,b\r\n1,\"x,y\"\r\n2,\r\n";

		TransformFormatResultV1 json = await host.ConvertAsync(TransformFormat.Csv, TransformFormat.Json, CSV).ConfigureAwait(true);
		TransformFormatResultV1 csv = await host.ConvertAsync(TransformFormat.Json, TransformFormat.Csv, json.Text!).ConfigureAwait(true);

		TransformStepsHost.AssertJson("""[{"a":"1","b":"x,y"},{"a":"2","b":""}]""", JsonNode.Parse(json.Text!));
		Assert.Equal(CSV, csv.Text);
	}

	[Fact]
	public async Task Convert_XmlToJsonAndBack_KeepsTheContent()
	{
		using TransformStepsHost host = new();
		const string XML = """<a id="1"><b>x</b><b y="2">z</b></a>""";

		TransformFormatResultV1 json = await host.ConvertAsync(TransformFormat.Xml, TransformFormat.Json, XML).ConfigureAwait(true);
		TransformFormatResultV1 xml = await host.ConvertAsync(TransformFormat.Json, TransformFormat.Xml, json.Text!).ConfigureAwait(true);

		Assert.True(XNode.DeepEquals(XElement.Parse(XML), XDocument.Parse(xml.Text!).Root), xml.Text);
	}

	[Fact]
	public async Task Convert_CsvToCsv_EscapesFormulasAndUsesTheDelimiter()
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.ConvertAsync(TransformFormat.Csv, TransformFormat.Csv, "a;b\r\n=1;2\r\n", new CsvOptionsV1(";")).ConfigureAwait(true);

		Assert.Equal("a;b\r\n'=1;2\r\n", result.Text);
	}

	[Fact]
	public async Task Convert_XmlWithADocumentTypeDefinition_Fails()
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ConvertAsync(TransformFormat.Xml, TransformFormat.Json, "<!DOCTYPE a><a/>")).ConfigureAwait(true);
	}

	[Fact]
	public async Task Convert_FileToFile_WritesBelowAnAllowedRoot()
	{
		using TransformStepsHost host = new();
		string source = host.WriteFile("in.csv", "a\r\n1\r\n");
		string destination = Path.Join(host.Root, "out.json");

		TransformFormatResultV1 result = await host.Steps.ConvertV1Async(
			new TransformConvertRequestV1(TransformFormat.Csv, TransformFormat.Json, new FileContentV1(null, source), DestinationPath: destination),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		string written = await File.ReadAllTextAsync(destination, TestContext.Current.CancellationToken).ConfigureAwait(true);
		TransformStepsHost.AssertJson("""[{"a":"1"}]""", JsonNode.Parse(written));
		Assert.Equal(destination, result.LocalPath);
		Assert.Null(result.Text);
		Assert.Equal(new FileInfo(destination).Length, result.ByteCount);
	}

	[Fact]
	public async Task Convert_WithARefusedDestination_FailsAndWritesNothing()
	{
		using TransformStepsHost host = new();
		string destination = Path.Join(host.Outside, "out.json");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ConvertAsync(TransformFormat.Json, TransformFormat.Json, "1", destination: destination)).ConfigureAwait(true);

		Assert.False(File.Exists(destination));
	}

	[Theory]
	[InlineData(4, 1000)]
	[InlineData(1000, 4)]
	public async Task Convert_OverALimit_FailsAndWritesNothing(int inputLimit, int outputLimit)
	{
		using TransformStepsHost host = new(options =>
		{
			options.MaxInputBytes = inputLimit;
			options.MaxOutputBytes = outputLimit;
		});
		string destination = Path.Join(host.Root, "out.json");

		await Assert.ThrowsAsync<StepFailureException>(() => host.ConvertAsync(TransformFormat.Csv, TransformFormat.Json, "a\r\n1\r\n", destination: destination)).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(host.Root));
	}
}
