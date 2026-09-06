// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Implemented by a transcript that keeps a failure of its store to itself (it never throws) so that the session can still tell that an entry was lost.
/// </summary>
/// <remarks>
/// <para>
/// A transcript is a record. A transcript that cannot keep an entry either throws from <see cref="ISessionTranscript.AppendAsync"/>, which the recorder of the session turns into a failure of the session, or
/// reports through this interface that it has stopped; the recorder checks it after every entry. The file transcript is isolated from its store by design (it logs once and drops what follows), so it reports here.
/// </para>
/// </remarks>
internal interface ISessionTranscriptFaults
{
	/// <summary>Gets whether the store failed and the transcript stopped keeping entries.</summary>
	/// <value><see langword="true"/> once a failure of the store disabled the transcript; it never becomes <see langword="false"/> again. Reaching the size limit is not a failure.</value>
	bool IsFaulted { get; }
}
