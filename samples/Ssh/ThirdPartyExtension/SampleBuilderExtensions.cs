// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// The verbs of the sample.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SampleBuilderExtensions
{
	/// <summary>Adds everything the sample has, by calling its verbs one by one.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="auditSink">The sink that takes the audit events.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder AddSample<TBuilder>(this TBuilder builder, SampleAuditSink auditSink)
		where TBuilder : ISshFeatureBuilder
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(auditSink);

		return builder
			.ConfigureAlgorithms(scope => scope.AddSampleCipher())
			.ConfigureChannels(scope => scope.AddSampleSubsystem())
			.ConfigureForwarding(scope => scope.AddSampleForwarding())
			.ConfigureGovernance(scope => scope.AddSampleAuditSink(auditSink));
	}

	/// <summary>Adds the sample cipher.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddSampleCipher(this ISshAlgorithmsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
		return scope.AddCipher(SampleNames.OWNER, new SampleCipherAlgorithm());
	}

	/// <summary>Adds the sample subsystem.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshChannelsBuilder AddSampleSubsystem(this ISshChannelsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
		return scope.AddSubsystem(SampleNames.OWNER, new SampleEchoSubsystem());
	}

	/// <summary>Adds the sample forwarding protocol, with its connector and listener factory.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshForwardingBuilder AddSampleForwarding(this ISshForwardingBuilder scope)
	{
		ArgumentNullException.ThrowIfNull(scope);
		SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);

		return scope
			.AddForwardingProtocol(SampleNames.OWNER, new SampleForwardingProtocol())
			.AddForwardingConnector(SampleNames.OWNER, new SampleForwardingConnector())
			.AddForwardingListenerFactory(SampleNames.OWNER, new SampleForwardingListenerFactory());
	}

	/// <summary>Adds the sample audit sink.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="sink">The sink, which the host keeps to read the events.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshGovernanceBuilder AddSampleAuditSink(this ISshGovernanceBuilder scope, SampleAuditSink sink)
	{
		SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
		return scope.AddAuditSink(SampleNames.OWNER, SampleNames.AUDIT_SINK, sink);
	}

	/// <summary>Adds the sample middleware, which refuses a command line that holds a control character.</summary>
	/// <remarks>
	/// It is a server middleware, so it is not part of <see cref="AddSample{TBuilder}"/>, which takes a builder of either
	/// side. An application orders it by the name <c>OWNER/COMMAND_MIDDLEWARE</c> of <see cref="SampleNames"/>.
	/// </remarks>
	/// <param name="builder">The builder.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static ISshServerBuilder AddSampleCommandMiddleware(this ISshServerBuilder builder)
	{
		SshFeatureOperations.RequireContract(builder, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
		return builder.AddMiddleware(SampleNames.OWNER, SampleNames.COMMAND_MIDDLEWARE, new SampleCommandMiddleware());
	}
}
