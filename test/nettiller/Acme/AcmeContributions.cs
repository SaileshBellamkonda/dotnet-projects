// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The contributions of the Acme package, a stand-in for a package outside NetTiller: the names of its steps and its workflow, registered with an engine through the public <see cref="Contributions.TryRegister"/>, the way every package that
/// contributes work to an engine registers it.
/// </summary>
/// <remarks>
/// <para>
/// A package author copies this shape. The names are constants that follow the name policy of <see cref="ContributedNames"/>: the pack of the package first, then one or more segments, and a version of the form <c>V1</c>. The verb hands
/// the names to <see cref="Contributions.TryRegister"/> with the owner constant of the package, the service key of the credential domain, the contract type and the call of the engine, and the ledger decides whether this is the first time:
/// a second call registers nothing and the engine is not called again. The engine is a stand-in here (<see cref="AcmeEngine"/>), which records what it was asked to register under the final names that the policy derives.
/// </para>
/// </remarks>
internal static class AcmeContributions
{
	/// <summary>The pack of the Acme package.</summary>
	internal const string PACK = "Acme";

	/// <summary>The name of the Acme echo step.</summary>
	internal const string ECHO_STEP = "Acme/Echo";

	/// <summary>The name of the Acme audit step, a name of three segments.</summary>
	internal const string AUDIT_STEP = "Acme/Audit/Write";

	/// <summary>The name of the Acme report workflow.</summary>
	internal const string REPORT_WORKFLOW = "Acme/Report";

	/// <summary>The version of every Acme name.</summary>
	internal const string VERSION = "V1";

	/// <summary>Registers the Acme steps with an engine, once for the engine and the credential domain.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="engine">The engine stand-in; it stands for one worker, as a builder of the workflow engine does.</param>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the steps were registered by this call; <see langword="false"/> when an earlier call registered them.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="engine"/> is <see langword="null"/>.</exception>
	internal static bool AddAcmeSteps(this IServiceCollection services, AcmeEngine engine, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(engine);

		return Contributions.TryRegister(
			services,
			engine,
			ContributionKind.Step,
			PACK,
			AcmeVerbs.OWNER,
			serviceKey,
			typeof(IAcmeSteps),
			[(ECHO_STEP, VERSION), (AUDIT_STEP, VERSION)],
			() => engine.Register([ContributedNames.FinalName(serviceKey, ECHO_STEP), ContributedNames.FinalName(serviceKey, AUDIT_STEP)]));
	}

	/// <summary>Registers the Acme workflow with an engine, once for the engine.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="engine">The engine stand-in.</param>
	/// <returns><see langword="true"/> when the workflow was registered by this call; <see langword="false"/> when an earlier call registered it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="engine"/> is <see langword="null"/>.</exception>
	internal static bool AddAcmeWorkflows(this IServiceCollection services, AcmeEngine engine)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(engine);

		return Contributions.TryRegister(
			services,
			engine,
			ContributionKind.Workflow,
			PACK,
			AcmeVerbs.OWNER,
			credentialDomain: null,
			typeof(AcmeReportWorkflow),
			[(REPORT_WORKFLOW, VERSION)],
			() => engine.Register([REPORT_WORKFLOW]));
	}

	/// <summary>The contract of the Acme steps: the interface that the engine reads the step names from.</summary>
	internal interface IAcmeSteps;

	/// <summary>The Acme workflow, a class that the engine would run by its name and version.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "The engine creates the workflow when it runs it; the registration only names the type.")]
	internal sealed class AcmeReportWorkflow;

	/// <summary>The engine stand-in: the registrations that the engine was asked to make, in order.</summary>
	internal sealed class AcmeEngine
	{
		private readonly List<string> _registered = [];

		/// <summary>Gets the names that the engine was asked to register.</summary>
		/// <value>The names, in the order of the calls.</value>
		internal IReadOnlyList<string> Registered => _registered;

		/// <summary>Registers names with the engine.</summary>
		/// <param name="names">The names the engine registers.</param>
		internal void Register(IReadOnlyList<string> names) => _registered.AddRange(names);
	}
}
