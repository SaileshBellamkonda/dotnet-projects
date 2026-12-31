// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Reading;

/// <summary>
/// The limits of one operation.
/// </summary>
/// <remarks>
/// <para>
/// A count equal to a limit is allowed. A program may set any positive value; it cannot switch a limit off.
/// </para>
/// </remarks>
public sealed record LodeLimits
{
	/// <summary>Gets the defaults for the request body of an HTTP server, which are smaller.</summary>
	/// <value>New limits with <see cref="MaxDocumentBytes"/> 1048576 and <see cref="MaxNodes"/> 100000.</value>
	public static LodeLimits Request => new() { MaxDocumentBytes = 1048576, MaxNodes = 100000 };

	/// <summary>Gets the limit on the bytes of one input.</summary>
	/// <value>The default is 16777216.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxDocumentBytes { get; init => field = Positive(value); } = 16777216;

	/// <summary>Gets the limit on the bytes of all inputs of an operation.</summary>
	/// <value>The default is 67108864.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public long MaxTotalBytes { get; init => field = Positive(value); } = 67108864;

	/// <summary>Gets the limit on the bytes of one loaded schema.</summary>
	/// <value>The default is 1048576.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxSchemaBytes { get; init => field = Positive(value); } = 1048576;

	/// <summary>Gets the limit on the nesting levels.</summary>
	/// <value>The default is 64.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxDepth { get; init => field = Positive(value); } = 64;

	/// <summary>Gets the limit on the nested evaluations in progress.</summary>
	/// <value>The default is 512.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxEvaluationDepth { get; init => field = Positive(value); } = 512;

	/// <summary>Gets the limit on the values of an operation.</summary>
	/// <value>The default is 1000000.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxNodes { get; init => field = Positive(value); } = 1000000;

	/// <summary>Gets the limit on the UTF-8 bytes of one string or bytes value.</summary>
	/// <value>The default is 4194304.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxStringBytes { get; init => field = Positive(value); } = 4194304;

	/// <summary>Gets the limit on the UTF-8 bytes of one key, label or tag name.</summary>
	/// <value>The default is 1024.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxKeyBytes { get; init => field = Positive(value); } = 1024;

	/// <summary>Gets the limit on the characters of one number or duration.</summary>
	/// <value>The default is 1024.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxNumberChars { get; init => field = Positive(value); } = 1024;

	/// <summary>Gets the limit on the operators of one expression or type.</summary>
	/// <value>The default is 1000.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxExpressionOperators { get; init => field = Positive(value); } = 1000;

	/// <summary>Gets the limit on the evaluation work.</summary>
	/// <value>The default is 1000000.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public long MaxExpressionSteps { get; init => field = Positive(value); } = 1000000;

	/// <summary>Gets the limit on the bytes of the strings that evaluation creates.</summary>
	/// <value>The default is 67108864.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public long MaxComputedBytes { get; init => field = Positive(value); } = 67108864;

	/// <summary>Gets the limit on the UTF-8 bytes of one pattern.</summary>
	/// <value>The default is 1024.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxPatternBytes { get; init => field = Positive(value); } = 1024;

	/// <summary>Gets the limit on the size of one pattern with its repetitions written out.</summary>
	/// <value>The default is 1000.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxPatternSize { get; init => field = Positive(value); } = 1000;

	/// <summary>Gets the limit on the distinct patterns of an operation.</summary>
	/// <value>The default is 64.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxPatterns { get; init => field = Positive(value); } = 64;

	/// <summary>Gets the limit on the validation work.</summary>
	/// <value>The default is 10000000.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public long MaxValidationSteps { get; init => field = Positive(value); } = 10000000;

	/// <summary>Gets the limit on the imported documents and loaded schemas.</summary>
	/// <value>The default is 16.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxImports { get; init => field = Positive(value); } = 16;

	/// <summary>Gets the limit on the imports inside imports.</summary>
	/// <value>The default is 8.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxImportDepth { get; init => field = Positive(value); } = 8;

	/// <summary>Gets the limit on the time spent in resolvers.</summary>
	/// <value>The default is 10 seconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public TimeSpan ResolveTimeout { get; init => field = Positive(value); } = TimeSpan.FromSeconds(10);

	/// <summary>Gets the limit on the time spent in host functions.</summary>
	/// <value>The default is 10 seconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public TimeSpan HostTimeout { get; init => field = Positive(value); } = TimeSpan.FromSeconds(10);

	/// <summary>Gets the limit on the diagnostics returned.</summary>
	/// <value>The default is 100.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero or negative.</exception>
	public int MaxDiagnostics { get; init => field = Positive(value); } = 100;

	private static int Positive(int value, [CallerMemberName] string? member = null)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, member);
		return value;
	}

	private static long Positive(long value, [CallerMemberName] string? member = null)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, member);
		return value;
	}

	private static TimeSpan Positive(TimeSpan value, [CallerMemberName] string? member = null)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero, member);
		return value;
	}
}
