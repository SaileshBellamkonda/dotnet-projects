// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Core;

/// <summary>
/// Represents an empty Durable Task Framework activity result with no data payload, used for operations where completion indication is more important than returned data.
/// </summary>
/// <remarks>
/// <para>
/// This record is designed for activities that perform side effects such as sending notifications, performing cleanup operations,
/// updating status, or executing commands where the act of completion is the primary concern rather than returning specific data.
/// </para>
/// <para>
/// While this result contains no strongly-typed data properties, it inherits the <see cref="BaseResult.AdditionalData"/> property
/// which can be used for optional metadata, diagnostic information, or execution metrics when needed.
/// </para>
/// </remarks>
/// <seealso cref="BaseResult"/>
/// <seealso cref="ActivityResponse"/>
public record EmptyResult : BaseResult;
