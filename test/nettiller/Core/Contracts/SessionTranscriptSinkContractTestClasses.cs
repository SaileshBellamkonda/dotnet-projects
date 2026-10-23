// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The transcript sink contract, run against <see cref="FileSessionTranscriptSink"/>; the harness reads the NDJSON files back.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class FileSessionTranscriptSinkContractTests : SessionTranscriptSinkContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionTranscriptSinkContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionTranscriptSinkContractHarness>(new FileSessionTranscriptSinkHarness());
}

/// <summary>
/// The transcript sink contract, run against the in-memory sink of the tests of the plugin API.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class MemorySessionTranscriptSinkContractTests : SessionTranscriptSinkContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionTranscriptSinkContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionTranscriptSinkContractHarness>(new MemorySessionTranscriptSinkHarness());
}

/// <summary>
/// The transcript sink contract, run against the composite that fans a transcript out to several sinks.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class CompositeSessionTranscriptSinkContractTests : SessionTranscriptSinkContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISessionTranscriptSinkContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISessionTranscriptSinkContractHarness>(new CompositeSessionTranscriptSinkHarness());
}
