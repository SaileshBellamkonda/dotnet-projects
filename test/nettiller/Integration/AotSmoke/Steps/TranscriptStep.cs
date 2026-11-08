// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The session transcript: the default domain recorded every session into the directory of its options. After the application is disposed (which closes the sessions) the files are
/// read back: every one is a transcript, the text of the device is in it and the password the device echoed is not.
/// </summary>
internal static class TranscriptStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("transcripts");
		await host.DisposeProviderAsync();

		string[] files = Directory.Exists(host.TranscriptDirectory)
			? [.. Directory.EnumerateFiles(host.TranscriptDirectory, "*.ndjson", SearchOption.AllDirectories).Order(StringComparer.Ordinal)]
			: [];
		SmokeOutput.Check("the sessions of the default domain left transcripts", files.Length > 0);

		int headers = 0;
		int reads = 0;
		int closes = 0;
		bool leak = false;
		bool masked = false;
		foreach (string file in files)
		{
			string[] lines = await File.ReadAllLinesAsync(file, cancellationToken);
			if (lines.Length > 0 && lines[0].Contains("\"schema\":\"goldbull.nettiller.transcript/1\"", StringComparison.Ordinal))
			{
				headers++;
			}

			foreach (string line in lines)
			{
				using JsonDocument entry = JsonDocument.Parse(line);
				if (entry.RootElement.TryGetProperty("d", out JsonElement direction))
				{
					reads += direction.ValueEquals("read") ? 1 : 0;
					closes += direction.ValueEquals("close") ? 1 : 0;
				}

				if (entry.RootElement.TryGetProperty("x", out JsonElement text))
				{
					string value = text.GetString() ?? string.Empty;
					leak |= value.Contains(ScriptedTelnetDevice.ACCOUNT_PASSWORD, StringComparison.Ordinal);
					masked |= value.Contains("********", StringComparison.Ordinal);
				}
			}
		}

		SmokeOutput.Check("every transcript starts with its header", headers == files.Length);
		SmokeOutput.Check("the transcripts hold what the device sent", reads > 0);
		SmokeOutput.Check("the transcripts record the close", closes > 0);
		SmokeOutput.Check("the password the device echoed is masked in the transcripts", masked && !leak);
	}
}
