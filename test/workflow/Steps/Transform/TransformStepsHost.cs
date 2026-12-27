// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The Transform steps as a host registers them, with a temporary folder as the one allowed root.</summary>
internal sealed class TransformStepsHost : IDisposable
{
	private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory("transform-steps-");
	private readonly ServiceProvider _provider;

	public TransformStepsHost(Action<TransformStepOptions>? configure = null)
	{
		Root = Directory.CreateDirectory(Path.Join(_temporary.FullName, "allowed")).FullName;
		Outside = Directory.CreateDirectory(Path.Join(_temporary.FullName, "outside")).FullName;

		ServiceCollection services = [];
		services.Configure<TransformStepOptions>(Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			options.AllowedRoots.Add(Root);
			configure?.Invoke(options);
		});
		new RecordingStepWorkerBuilder(services).AddTransformSteps();
		_provider = services.BuildServiceProvider();
		Steps = _provider.GetRequiredService<ITransformSteps>();
	}

	public ITransformSteps Steps { get; }

	/// <summary>Gets the allowed root.</summary>
	public string Root { get; }

	/// <summary>Gets a folder beside the allowed root.</summary>
	public string Outside { get; }

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	public Task<TransformParseResultV1> ParseAsync(TransformFormat format, string text, CsvOptionsV1? csv = null, string? select = null)
		=> Steps.ParseV1Async(new TransformParseRequestV1(format, new FileContentV1(text, null), csv, select), Token);

	public Task<TransformFormatResultV1> FormatAsync(
		TransformFormat format,
		string json,
		CsvOptionsV1? csv = null,
		string? xmlRootName = null,
		bool indented = false,
		string? destination = null)
		=> Steps.FormatV1Async(new TransformFormatRequestV1(format, JsonNode.Parse(json)!, csv, xmlRootName, indented, destination), Token);

	public Task<TransformFormatResultV1> ConvertAsync(
		TransformFormat from,
		TransformFormat to,
		string text,
		CsvOptionsV1? csv = null,
		string? destination = null,
		string? xmlRootName = null)
		=> Steps.ConvertV1Async(new TransformConvertRequestV1(from, to, new FileContentV1(text, null), csv, xmlRootName, destination), Token);

	public Task<TransformMapResultV1> MapAsync(string json, string expression)
		=> Steps.MapV1Async(new TransformMapRequestV1(JsonNode.Parse(json)!, expression), Token);

	public async Task<string> FillAsync(string template, string json, TemplateEscaping escaping = TemplateEscaping.None)
	{
		TransformTemplateResultV1 result = await Steps.TemplateV1Async(new TransformTemplateRequestV1(template, JsonNode.Parse(json)!, escaping), Token).ConfigureAwait(false);
		return result.Text;
	}

	/// <summary>Writes a UTF-8 file without a byte order mark into the allowed root.</summary>
	public string WriteFile(string name, string content)
	{
		string path = Path.Join(Root, name);
		File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return path;
	}

	public static void AssertJson(string expected, JsonNode? actual)
		=> Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Expected {expected}, got {actual?.ToJsonString() ?? "null"}.");

	public void Dispose()
	{
		_provider.Dispose();
		_temporary.Delete(recursive: true);
	}
}
