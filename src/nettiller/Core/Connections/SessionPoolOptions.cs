// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The settings of the session pool, as the client runs them. Built from the <c>SessionPool*</c> members of <see cref="NetTillerOptions"/>, which document the behavior.
/// </summary>
/// <remarks>
/// The messages of <see cref="Validate"/> name the options of <see cref="NetTillerOptions"/>, the place where a value is set.
/// </remarks>
internal sealed class SessionPoolOptions
{
	/// <summary>Gets or sets whether sessions are pooled.</summary>
	/// <value><see langword="false"/> by default.</value>
	internal bool Enabled { get; set; }

	/// <summary>Gets or sets the most idle sessions the pool keeps.</summary>
	/// <value>From 1 to 256; 8 by default. When the pool is full the session that has been idle longest is closed to make room.</value>
	internal int MaxIdleSessions { get; set; } = 8;

	/// <summary>Gets or sets how long a session may stay idle in the pool.</summary>
	/// <value>From one second to 24 hours; one minute by default.</value>
	internal TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets how long a session may live, counted from the connect, however often it is reused.</summary>
	/// <value>From one second to 24 hours and at least <see cref="IdleTimeout"/>; 15 minutes by default.</value>
	internal TimeSpan MaxLifetime { get; set; } = TimeSpan.FromMinutes(15);

	/// <summary>Finds every problem with the settings.</summary>
	/// <returns>One short fixed message per problem, naming the option and never its value; empty when the settings are valid.</returns>
	internal IReadOnlyList<string> Validate()
	{
		List<string> problems = [];
		TimeSpan day = TimeSpan.FromHours(24);

		if (MaxIdleSessions is < 1 or > 256)
		{
			problems.Add("SessionPoolMaxIdleSessions must be from 1 to 256.");
		}

		if (IdleTimeout < TimeSpan.FromSeconds(1) || IdleTimeout > day)
		{
			problems.Add("SessionPoolIdleTimeout must be from one second to 24 hours.");
		}

		if (MaxLifetime < TimeSpan.FromSeconds(1) || MaxLifetime > day || MaxLifetime < IdleTimeout)
		{
			problems.Add("SessionPoolMaxLifetime must be from one second to 24 hours and at least SessionPoolIdleTimeout.");
		}

		return problems;
	}
}
