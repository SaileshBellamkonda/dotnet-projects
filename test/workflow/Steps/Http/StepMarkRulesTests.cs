// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Attributes;
using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.Http;

/// <summary>
/// Covers the mark check that the step libraries share, with small fake libraries. The rule under test: a definition calls only a step or
/// workflow that declares <c>ConnectionsMarked</c>, every connection name carries <c>[ConnectionName]</c> and every secret <c>[SecretValue]</c>,
/// at every depth.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StepMarkRulesTests
{
	[Fact]
	public async Task ACorrectLibrary_GivesNoViolation()
	{
		IReadOnlyList<string> violations = await FindAsync(
			static builder => builder.AddAnnotatedStepsFromInterface<IMarkedSteps>().AddAnnotatedWorkflowsFrom(typeof(MarkedWorkflow)),
			new StepMarkExpectations
			{
				Connections = ["Fake/Marked@V1:request.connection", "Fake/Marked@V1:request.more[]", "Fake/MarkedWorkflow@V1:connectionName"],
				NotSecret = ["Fake/Marked@V1:request.tokenUrl"],
			}).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	[Fact]
	public async Task AStepAndAWorkflowWithoutTheMark_AreReported_UnlessListed()
	{
		static void Register(IWorkflowWorkerBuilder builder)
			=> builder.AddAnnotatedStepsFromInterface<IUnmarkedSteps>().AddAnnotatedWorkflowsFrom(typeof(UnmarkedWorkflow));

		IReadOnlyList<string> violations = await FindAsync(Register).ConfigureAwait(true);
		IReadOnlyList<string> listed = await FindAsync(Register, new StepMarkExpectations { Unmarked = ["Fake/Unmarked@V1", "Fake/UnmarkedWorkflow@V1"] }).ConfigureAwait(true);

		Assert.Equal(
			["Fake/Unmarked@V1 does not declare ConnectionsMarked.", "Fake/UnmarkedWorkflow@V1 does not declare ConnectionsMarked."],
			violations);
		Assert.Empty(listed);
	}

	[Fact]
	public async Task AListedStepThatDeclaresTheMark_IsReported()
	{
		IReadOnlyList<string> violations = await FindAsync(
			static builder => builder.AddAnnotatedStepsFromInterface<IMarkedSteps>(),
			new StepMarkExpectations { Unmarked = ["Fake/Marked@V1"] }).ConfigureAwait(true);

		Assert.Equal(["Fake/Marked@V1 is listed as unmarked but declares ConnectionsMarked."], violations);
	}

	// Positional record parameters, nested records, array items and dictionary values, each with a name the rule looks for.
	[Fact]
	public async Task UnmarkedMembers_AreReportedAtEveryDepth()
	{
		IReadOnlyList<string> violations = await FindAsync(static builder => builder.AddAnnotatedStepsFromInterface<ILeakySteps>()).ConfigureAwait(true);

		Assert.Equal(
			[
				"Fake/Leaky@V1:apiKey is a secret but is not marked with [SecretValue].",
				"Fake/Leaky@V1:request.connectionName is a connection name but is not marked with [ConnectionName].",
				"Fake/Leaky@V1:request.inner.password is a secret but is not marked with [SecretValue].",
				"Fake/Leaky@V1:request.items[].clientSecret is a secret but is not marked with [SecretValue].",
				"Fake/Leaky@V1:request.map{}.accessToken is a secret but is not marked with [SecretValue].",
				"Fake/Leaky@V1:request.passphrases is a secret but is not marked with [SecretValue].",
				"Fake/Leaky@V1:request.privateKey is a secret but is not marked with [SecretValue].",
			],
			violations);
	}

	[Fact]
	public async Task AnExpectedConnectionThatIsNotMarked_IsReported()
	{
		IReadOnlyList<string> violations = await FindAsync(
			static builder => builder.AddAnnotatedStepsFromInterface<IMarkedSteps>(),
			new StepMarkExpectations
			{
				Connections = ["Fake/Marked@V1:request.target", "Fake/Marked@V1:request.missing"],
				NotSecret = ["Fake/Marked@V1:request.tokenUrl"],
			}).ConfigureAwait(true);

		Assert.Equal(
			[
				"Fake/Marked@V1:request.missing is expected to be marked with [ConnectionName] but is not.",
				"Fake/Marked@V1:request.target is expected to be marked with [ConnectionName] but is not.",
			],
			violations);
	}

	private static async Task<IReadOnlyList<string>> FindAsync(Action<IWorkflowWorkerBuilder> register, StepMarkExpectations? expectations = null)
	{
		using CancellationTokenSource limit = new(TimeSpan.FromSeconds(30));
		return await StepMarkRules.FindAsync(register, expectations, limit.Token).ConfigureAwait(true);
	}

	private interface IMarkedSteps
	{
		[Step(Name = "Fake/Marked", Version = "V1", ConnectionsMarked = true)]
		Task RunAsync(MarkedRequest request);
	}

	private interface IUnmarkedSteps
	{
		[Step(Name = "Fake/Unmarked", Version = "V1")]
		Task RunAsync(string connectionName);
	}

	private interface ILeakySteps
	{
		[Step(Name = "Fake/Leaky", Version = "V1", ConnectionsMarked = true)]
		Task RunAsync(LeakyRequest request, string apiKey);
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the schema from it.")]
	private sealed record MarkedRequest(
		[ConnectionName("http")] string Connection,
		[ConnectionName] IReadOnlyList<string> More,
		[SecretValue] string Password,
		[SecretValue] Dictionary<string, string> Secrets,
		string TokenUrl,
		string Target,
		int MaxTokens);

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the schema from it.")]
	private sealed record LeakyRequest(
		string ConnectionName,
		LeakyInner Inner,
		IReadOnlyList<LeakyItem> Items,
		IReadOnlyDictionary<string, LeakyValue> Map,
		IReadOnlyList<string> Passphrases,
		string? PrivateKey);

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the schema from it.")]
	private sealed record LeakyInner(string Password);

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the schema from it.")]
	private sealed record LeakyItem(string ClientSecret);

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the schema from it.")]
	private sealed record LeakyValue(string AccessToken);

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the input schema from it.")]
	private sealed record MarkedInput : BaseInput
	{
		[ConnectionName("http")]
		public string ConnectionName { get; init; } = string.Empty;
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute; nothing runs it.")]
	[Workflow(Name = "Fake/MarkedWorkflow", Version = "V1", ConnectionsMarked = true)]
	private sealed class MarkedWorkflow : WorkflowBase<MarkedInput, EmptyResult>
	{
		protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, MarkedInput input) => Task.FromResult(new EmptyResult());
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute; nothing runs it.")]
	[Workflow(Name = "Fake/UnmarkedWorkflow", Version = "V1")]
	private sealed class UnmarkedWorkflow : WorkflowBase<MarkedInput, EmptyResult>
	{
		protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, MarkedInput input) => Task.FromResult(new EmptyResult());
	}
}
