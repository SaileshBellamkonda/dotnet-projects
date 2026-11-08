// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="PortDownOrchestrationContainerLabTests"/>: three <c>linux</c>-kind nodes joined by one veth link per test (<c>n1:ethK</c> — <c>n2:ethK</c>). <c>n1</c> runs the real OpenSSH server the
/// orchestration connects to; <c>n2</c> is an Alpine peer whose interfaces a test brings down to give <c>n1</c> a real, externally caused "port down" condition; <c>n3</c> is a second OpenSSH server whose user has no
/// <c>sudo</c> rights, the device of the one test whose remediation must fail.
/// </summary>
/// <remarks>
/// Deployed once for the whole test class (see <see cref="ClabLabFixture"/>). Each test owns its own link, so no test sees another's link state and the order of the tests does not matter: the constants below name the
/// interface (on <c>n1</c> and on <c>n2</c>) each test owns.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class PortDownLab : ClabLabFixture
{
	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the diagnose-only test owns.</summary>
	internal const string DIAGNOSE_INTERFACE = "eth1";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the remediation test owns.</summary>
	internal const string REMEDIATE_INTERFACE = "eth2";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the already-up test owns; its link stays up.</summary>
	internal const string ALREADY_UP_INTERFACE = "eth3";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the admin-down test owns; the test shuts it down on <c>n1</c> itself.</summary>
	internal const string ADMIN_DOWN_INTERFACE = "eth4";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the no-allow-pattern policy test owns.</summary>
	internal const string NO_ALLOW_INTERFACE = "eth5";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the deny-pattern policy test owns.</summary>
	internal const string DENY_INTERFACE = "eth6";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the dry-run test owns.</summary>
	internal const string PLANNED_INTERFACE = "eth7";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the multi-interface test owns and takes down.</summary>
	internal const string MULTI_DOWN_INTERFACE = "eth8";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the multi-interface test owns and leaves up.</summary>
	internal const string MULTI_UP_INTERFACE = "eth9";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the device-type detection test owns.</summary>
	internal const string DETECT_INTERFACE = "eth10";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the restored test owns.</summary>
	internal const string RESTORED_INTERFACE = "eth11";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the flapping test owns.</summary>
	internal const string FLAPPING_INTERFACE = "eth12";

	/// <summary>The interface (on <c>n1</c> and on <c>n2</c>) the recovered-without-action test owns.</summary>
	internal const string RECOVERED_INTERFACE = "eth13";

	/// <summary>The interface of <c>n3</c> the remediation-failed test owns.</summary>
	internal const string UNPRIVILEGED_INTERFACE = "eth1";

	/// <summary>The interface of <c>n2</c> that is the other end of <c>n3</c>'s <see cref="UNPRIVILEGED_INTERFACE"/>.</summary>
	internal const string UNPRIVILEGED_PEER_INTERFACE = "eth14";

	private static readonly string[] _sharedInterfaces =
	[
		DIAGNOSE_INTERFACE,
		REMEDIATE_INTERFACE,
		ALREADY_UP_INTERFACE,
		ADMIN_DOWN_INTERFACE,
		NO_ALLOW_INTERFACE,
		DENY_INTERFACE,
		PLANNED_INTERFACE,
		MULTI_DOWN_INTERFACE,
		MULTI_UP_INTERFACE,
		DETECT_INTERFACE,
		RESTORED_INTERFACE,
		FLAPPING_INTERFACE,
		RECOVERED_INTERFACE,
	];

	/// <summary>Gets the login (and sudo) password of <c>n1</c> and <c>n3</c>, generated per fixture.</summary>
	public string Password { get; } = ClabLabs.NewPassword();

	/// <inheritdoc/>
	protected override ContainerLabTopology BuildTopology()
	{
		ContainerLabTopologyBuilder builder = ContainerLabTopologyBuilder.Create("clab-nt-portdown")
			.AddOpenSshNode("n1", Password)
			.AddAlpineNode("n2")
			.AddOpenSshNode("n3", Password, sudo: false);

		foreach (string name in _sharedInterfaces)
		{
			_ = builder.AddLink($"n1:{name}", $"n2:{name}");
		}

		return builder.AddLink($"n3:{UNPRIVILEGED_INTERFACE}", $"n2:{UNPRIVILEGED_PEER_INTERFACE}").Build();
	}

	/// <inheritdoc/>
	protected override async Task PrepareAsync(DeployedContainerLab lab, CancellationToken cancellationToken)
	{
		_ = await ClabLabs.WaitForSshAsync(lab, "n1", cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await ClabLabs.WaitForSshAsync(lab, "n3", cancellationToken: cancellationToken).ConfigureAwait(false);
	}
}
