// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowWorker;

/// <summary>
/// Tests the built-in connector of the worker sample: its document loads, the worker builds without the secret of its
/// connection, and that connection admits the steps by their exact names and nothing wider.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParcelsConnectorTests
{
	private const string RESOURCE = "Web.WorkflowWorker.parcels.json";

	private static readonly string[] _settings =
	[
		"--WorkflowWorker:BaseAddress=https://api.example.invalid/",
		"--WorkflowWorker:HubName=default",
		"--WorkflowWorker:ApiKey=not-a-real-key",
	];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task BuildHost_WithoutTheSecret_AdmitsEveryStepOfTheConnectorByItsExactName()
	{
		RestConnectorDefinition definition = Definition();
		using IHost host = Program.BuildHost(_settings);
		IConnectionSource source = host.Services.GetRequiredService<IConnectionSource>();

		List<string> expected = [];
		foreach (string operation in definition.Operations.Keys)
		{
			foreach (string prefix in (string[])["Rest", "RestPublished"])
			{
				string step = $"{prefix}/{definition.Name}/{operation}";
				ConnectionDefinition connection = await source.GetForStepAsync("parcels", step, Ct).ConfigureAwait(true);
				Assert.Equal(definition.ConnectionType, connection.Type);
				expected.Add(step);
			}
		}

		ConnectionDefinition parcels = await source.GetForStepAsync("parcels", expected[0], Ct).ConfigureAwait(true);
		Assert.Equal(expected.Order(StringComparer.Ordinal), parcels.AllowedSteps.Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task Connection_StatesTheMethodsAndPathsThatTheOperationsUse()
	{
		RestConnectorDefinition definition = Definition();
		using IHost host = Program.BuildHost(_settings);
		ConnectionDefinition connection = await host.Services.GetRequiredService<IConnectionSource>()
			.GetForStepAsync("parcels", $"Rest/{definition.Name}/{definition.Operations.Keys.First()}", Ct)
			.ConfigureAwait(true);

		IReadOnlyList<string> methods = connection.GetList("Limits:AllowedMethods");
		IReadOnlyList<string> prefixes = connection.GetList("Limits:AllowedPathPrefixes");

		Assert.All(definition.Operations.Values, operation =>
		{
			Assert.Contains(operation.Method, methods);
			Assert.Contains(prefixes, prefix => operation.Path.StartsWith(prefix, StringComparison.Ordinal));
		});
	}

	private static RestConnectorDefinition Definition()
	{
		using Stream document = typeof(EchoWorkflow).Assembly.GetManifestResourceStream(RESOURCE)
			?? throw new InvalidOperationException($"The worker sample has no resource '{RESOURCE}'.");
		return RestConnectorDefinition.Load(document);
	}
}
