// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// The port-state profile that applies to a device type, with the two facts about the platform that the flow needs next to it and that the reader derives from the descriptor of the platform.
/// </summary>
/// <remarks>
/// <para>
/// The authored <see cref="PortStateProfile"/> holds what a platform author states: commands and patterns. Whether a change on the platform takes effect only with a commit, and whether the candidate
/// configuration is shared between sessions, are not stated twice: they follow from <see cref="PlatformDescriptor.Commit"/>. The reader (<see cref="PortStateExtensions.GetPortStateProfile"/>) derives them, so
/// a reader of the descriptor never sees a wrong flag and an author cannot contradict the commit model.
/// </para>
/// <para>
/// Two answers are equal when their profiles are equal (by content) and their flags are.
/// </para>
/// </remarks>
/// <param name="Profile">The profile of the platform, as authored.</param>
/// <param name="CommitAfter"><see langword="true"/> when a change on the platform takes effect only with a commit: the commit model of the platform is <see cref="CommitModel.Candidate"/>.</param>
/// <param name="SharedCandidate">
/// <see langword="true"/> when the candidate configuration of the platform is shared between sessions (Junos, PAN-OS), so that a commit can commit the pending, unrelated change of someone else too: the commit
/// model is <see cref="CommitModel.Candidate"/> and the lifetime of the candidate is <see cref="CandidateLifetime.Shared"/>.
/// </param>
public sealed record ResolvedPortStateProfile(PortStateProfile Profile, bool CommitAfter, bool SharedCandidate);
