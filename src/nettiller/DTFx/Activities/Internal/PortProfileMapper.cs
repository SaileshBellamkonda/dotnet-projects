// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Converts the port-state profile that the reader of the profiles project resolves for a platform into the plain data that the port profile activity returns.
/// </summary>
/// <remarks>
/// The data mirrors the members of <see cref="PortStateProfile"/> and the two flags of <see cref="ResolvedPortStateProfile"/> that the reader derives from the commit model of the platform, and holds only strings,
/// flags and lists of strings, so the history of an orchestration can hold it and the orchestration, which references neither the device library nor the profiles project, can compile it. Lists are copied, so neither side
/// can change the other.
/// </remarks>
internal static class PortProfileMapper
{
	/// <summary>
	/// Converts a profile.
	/// </summary>
	/// <param name="state">The profile with its derived flags, as <see cref="PortStateExtensions.GetPortStateProfile"/> resolves it.</param>
	/// <returns>The data, with every member of <see cref="ResolvedPortStateProfile.Profile"/> and the two flags of <paramref name="state"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="state"/> is <see langword="null"/>.</exception>
	public static PortProfileV2 ToDto(ResolvedPortStateProfile state)
	{
		ArgumentNullException.ThrowIfNull(state);

		PortStateProfile profile = state.Profile;
		return new PortProfileV2(
			profile.StatusCommand,
			[.. profile.DiagnosticCommands],
			[.. profile.ShutdownCommands],
			[.. profile.NoShutdownCommands],
			[.. profile.AdminDownPatterns],
			[.. profile.OperUpPatterns],
			[.. profile.ErrDisabledPatterns],
			[.. profile.NotFoundPatterns])
		{
			OperDownPatterns = [.. profile.OperDownPatterns],
			ManagementInterfacePatterns = [.. profile.ManagementInterfacePatterns],
			NamePattern = profile.NamePattern,
			CommitAfter = state.CommitAfter,
			SharedCandidate = state.SharedCandidate,
			RequiresExplicitAllow = profile.RequiresExplicitAllow,
			SupportsRemediation = profile.SupportsRemediation,
			EmptyReplyIsNotFound = profile.EmptyReplyIsNotFound,
			ExceptDeviceTypes = [.. profile.ExceptDeviceTypes],
		};
	}
}
