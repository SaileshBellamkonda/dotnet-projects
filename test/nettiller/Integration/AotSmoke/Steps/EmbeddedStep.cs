// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The reader of embedded resources: a source over the assembly of the host lists the resources below a prefix in ordinal order, opens each as a new stream that starts at its beginning and refuses a name that it does not list, the same
/// in every build mode.
/// </summary>
internal static class EmbeddedStep
{
	private const string PREFIX = "smoke-resources/";

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		cancellationToken.ThrowIfCancellationRequested();

		SmokeOutput.Section("embedded");
		EmbeddedTemplateSource source = new(typeof(EmbeddedStep).Assembly, PREFIX);
		SmokeOutput.Fact("resources", string.Join(',', source.Names));

		foreach (string name in source.Names)
		{
			using StreamReader reader = new(source.Open(name), Encoding.UTF8);
			SmokeOutput.Fact(name, await reader.ReadLineAsync(cancellationToken) ?? "(empty)");
		}

		await using Stream first = source.Open("alpha.txt");
		await using Stream second = source.Open("alpha.txt");
		SmokeOutput.Check("every call opens a new stream", !ReferenceEquals(first, second));
		SmokeOutput.Check("a stream starts at its beginning", first.Position == 0 && second.Position == 0);

		bool refused = false;
		try
		{
			await source.Open("missing.txt").DisposeAsync();
		}
		catch (FileNotFoundException)
		{
			refused = true;
		}

		SmokeOutput.Check("a name that is not listed is refused", refused);
	}
}
