// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class ContributedStepsTests
{
	// A contract with two steps, named as the pack Lab names them.
	private interface ILabSteps
	{
		[Step(Name = "Lab/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);

		[Step(Name = "Lab/Probe", Version = "V1")]
		Task<string> ProbeAsync(string text);
	}

	// A second contract of the pack Lab, so that one pack and one service key hold two contracts.
	private interface ILabExtraSteps
	{
		[Step(Name = "Lab/Extra", Version = "V1")]
		Task<string> ExtraAsync(string text);
	}

	// The contract above with its steps declared in the other order.
	private interface ILabReversedSteps
	{
		[Step(Name = "Lab/Probe", Version = "V1")]
		Task<string> ProbeAsync(string text);

		[Step(Name = "Lab/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	// A contract of the pack Lab whose one name continues into the namespace of the pack Probe.
	private interface ILabNestedSteps
	{
		[Step(Name = "Lab/Probe/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	// A contract of the pack Probe; registered for the domain keyed Lab its name is the one of the contract above.
	private interface IProbeSteps
	{
		[Step(Name = "Probe/Echo", Version = "V1")]
		Task<string> EchoAsync(string text);
	}

	// An interface that is no contract of steps.
	private interface IPlainService
	{
		Task<string> RunAsync(string text);
	}

	private sealed class LabSteps : ILabSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> ProbeAsync(string text) => Task.FromResult(text);
	}

	private sealed class LabExtraSteps : ILabExtraSteps
	{
		public Task<string> ExtraAsync(string text) => Task.FromResult(text);
	}

	private sealed class LabReversedSteps : ILabReversedSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> ProbeAsync(string text) => Task.FromResult(text);
	}

	private sealed class KeyedLabSteps : ILabSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> ProbeAsync(string text) => Task.FromResult(text);
	}

	private sealed class HostLabSteps : ILabSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);

		public Task<string> ProbeAsync(string text) => Task.FromResult(text);
	}

	private sealed class LabNestedSteps : ILabNestedSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	private sealed class ProbeSteps : IProbeSteps
	{
		public Task<string> EchoAsync(string text) => Task.FromResult(text);
	}

	private sealed class PlainService : IPlainService
	{
		public Task<string> RunAsync(string text) => Task.FromResult(text);
	}
}
