// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The subject and body of one notification.
/// </summary>
public sealed record AlertMessage
{
	/// <summary>The longest subject a composer returns.</summary>
	public const int MaxSubjectLength = 200;

	/// <summary>The longest body a composer returns.</summary>
	public const int MaxBodyLength = 4000;

	/// <summary>Gets the subject, used by channels that have one.</summary>
	/// <value>At most <see cref="MaxSubjectLength"/> characters.</value>
	public required string Subject { get; init; }

	/// <summary>Gets the body.</summary>
	/// <value>At most <see cref="MaxBodyLength"/> characters.</value>
	public required string Body { get; init; }
}
