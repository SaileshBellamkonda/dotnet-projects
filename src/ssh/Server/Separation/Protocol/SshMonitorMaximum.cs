// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>The fixed maxima of the monitor protocol: bytes for a field, items for a list.</summary>
/// <remarks>
/// <para>
/// The sender is assumed to be hostile, so every variable field has one and nothing is configurable.
/// </para>
/// <para>
/// Specification: RFC 4250 section 4.6.1 (names); RFC 4253 section 4.2 (identification); otherwise GoldBull design.
/// </para>
/// </remarks>
internal static class SshMonitorMaximum
{
	public const int NAME = 64;
	public const int USER = 256;
	public const int HOST = 255;
	public const int IDENTIFICATION = 255;
	public const int TEXT = 1024;
	public const int PATH = 4096;
	public const int COOKIE = 256;
	public const int KEY_BLOB = 64 * 1024;
	public const int SIGNATURE = 64 * 1024;
	public const int TOKEN = 64 * 1024;
	public const int FIELDS = 64 * 1024;
	public const int ACCESS_LIST = 64 * 1024;

	// The largest data one stream operation of the authority takes.
	public const int DATA = 256 * 1024;
	public const int KEX = 256 * 1024;
	public const int REQUEST_DATA = 128 * 1024;
	public const int MANIFEST = 32 * 1024;

	// The bytes of one stream that may be on their way in one direction, which both ends agree on.
	public const int WINDOW = 2 * DATA;
	public const int SECRET = 32;

	/// <summary>The bytes of a session that can be resumed that are on their way to the other process at once.</summary>
	public const int ACKNOWLEDGED = 16 * 1024;

	// One round of prompts or of answers: the largest packet of the default limits, so that what one process sends a
	// client passes here too.
	public const int ROUND = 256 * 1024;

	// A password, and a new one, arrive in one packet of the client, so each and their sum fit a round.
	public const int PASSWORD = ROUND;

	public const int METHODS = 32;
	public const int PROMPTS = ROUND / 8;
	public const int CANDIDATES = 16;
	public const int HOST_KEYS = 32;
	public const int ENTRIES = 64;
	public const int EXTENDED = 16;
	public const int EXTENDED_VALUE = 4096;
	public const int REPORT_FIELDS = 16;
	public const int REPORT_VALUE = 512;

	// A batch of directory entries is cut to this by its sender.
	public const int DIRECTORY_BATCH = 1024 * 1024;
}
