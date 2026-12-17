// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// The identity that an <see cref="ILogCallAuthorizer"/> derived from the caller of a call: the application it may write log entries for.
/// </summary>
/// <remarks>
/// The interceptor stores the identity in <see cref="ServerCallContext.UserState"/> under <see cref="UserStateKey"/>; <see cref="GrpcLogApi"/> reads it there, gives an entry without an
/// application id the id of the identity, and refuses an entry that names another application.
/// </remarks>
public sealed record LogCallIdentity
{
	/// <summary>The key under which the identity is stored in <see cref="ServerCallContext.UserState"/>.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	public const string UserStateKey = "GoldBull.LogMgmt.LogCallIdentity";

	/// <summary>Initializes a new instance of the <see cref="LogCallIdentity"/> record.</summary>
	/// <param name="applicationId">The application the caller may write for.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="applicationId"/> is the zero GUID.</exception>
	public LogCallIdentity(Guid applicationId)
	{
		if (applicationId == Guid.Empty)
		{
			throw new ArgumentException("The application id must not be the zero GUID.", nameof(applicationId));
		}

		ApplicationId = applicationId;
	}

	/// <summary>Gets the application the caller may write for.</summary>
	/// <value>A GUID other than the zero GUID.</value>
	public Guid ApplicationId { get; }
}
