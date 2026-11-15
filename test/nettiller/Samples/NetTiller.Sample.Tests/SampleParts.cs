// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The parts of the sample that a test holds on to: the loopback device a test scripts and reads back, the recording sink, audit sink and approval hook, and the two secret decoders.
/// </summary>
/// <remarks>
/// <para>
/// The sample is a set of verbs and keeps no state of its own, so a test builds the parts and passes them to <see cref="SampleBuilderExtensions.AddSample"/> (through <see cref="SamplePartsExtensions.AddSampleParts"/>),
/// the way a host that wants to read back what the sample recorded would. Passing the same parts to a second credential domain registers the same instances there.
/// </para>
/// </remarks>
internal sealed class SampleParts
{
	/// <summary>Initializes a new instance of the <see cref="SampleParts"/> class.</summary>
	/// <param name="device">The device the transport connects to, or <see langword="null"/> for a new one with the default prompt.</param>
	/// <param name="secretsDirectory">The directory whose files the <see cref="FileSecretDecoder"/> may read by name, or <see langword="null"/> for parts without that decoder.</param>
	/// <param name="environmentPrefix">The prefix that the name of a variable must have for the <see cref="EnvironmentSecretDecoder"/> to read it.</param>
	/// <param name="environmentReader">The function that reads a variable, or <see langword="null"/> for the environment of the process. A test passes a table, so that it never touches the real environment.</param>
	internal SampleParts(LoopbackDevice? device = null, string? secretsDirectory = null, string environmentPrefix = EnvironmentSecretDecoder.DEFAULT_PREFIX, Func<string, string?>? environmentReader = null)
	{
		Device = device ?? new LoopbackDevice();
		EnvironmentSecrets = new EnvironmentSecretDecoder(environmentPrefix, environmentReader);
		FileSecrets = secretsDirectory is null ? null : new FileSecretDecoder(secretsDirectory);
	}

	/// <summary>Gets the device the transport connects to, which a test scripts and reads back.</summary>
	/// <value>The device.</value>
	internal LoopbackDevice Device { get; }

	/// <summary>Gets the transcript sink.</summary>
	/// <value>The sink that keeps every session of the clients the parts are added to.</value>
	internal RecordingTranscriptSink Transcripts { get; } = new();

	/// <summary>Gets the audit sink.</summary>
	/// <value>The sink that keeps one event for every operation of the clients the parts are added to.</value>
	internal RecordingAuditSink Audit { get; } = new();

	/// <summary>Gets the approval hook.</summary>
	/// <value>The hook that allows every operation and records its kind.</value>
	internal RecordingApprovalHook Approvals { get; } = new();

	/// <summary>Gets the decoder for environment variables.</summary>
	/// <value>The decoder.</value>
	internal EnvironmentSecretDecoder EnvironmentSecrets { get; }

	/// <summary>Gets the decoder for files.</summary>
	/// <value>The decoder, or <see langword="null"/> when the parts were built without a directory.</value>
	internal FileSecretDecoder? FileSecrets { get; }
}
