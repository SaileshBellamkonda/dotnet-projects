// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents one structured record parsed from command output by an output template.
/// </summary>
/// <param name="Values">The scalar values, keyed by template value name.</param>
/// <param name="ListValues">The list values, keyed by template value name.</param>
/// <remarks>
/// The members are concrete generic collections of strings, with no <see cref="object"/>-, interface-, or
/// abstract-typed members, so the record round-trips through <see cref="TypelessJsonDataConverter"/>.
/// </remarks>
/// <seealso cref="DeviceCommandResultV2"/>
public sealed record DeviceParsedRecordV2(
	Dictionary<string, string> Values,
	Dictionary<string, List<string>> ListValues);
