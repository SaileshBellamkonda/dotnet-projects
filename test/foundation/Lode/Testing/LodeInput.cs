// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Testing;

/// <summary>
/// Reads inputs for the tests.
/// </summary>
/// <remarks>
/// <para>
/// A call into the library that throws fails the test by assertion.
/// </para>
/// </remarks>
internal static class LodeInput
{
	/// <summary>Runs a call into the library and asserts that it throws nothing.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="call">The call.</param>
	/// <returns>The result of the call.</returns>
	public static T Attempt<T>(Func<T> call)
	{
		T? result = default;
		Exception? exception = Record.Exception(() => result = call());
		Assert.Null(exception);
		return result ?? throw new InvalidOperationException("The call returned null.");
	}

	/// <summary>Reads a document given as text.</summary>
	/// <param name="text">The document.</param>
	/// <param name="createOptions">Creates the options, or null for the defaults.</param>
	/// <returns>What the read returned.</returns>
	public static LodeReadOutcome Read(string text, Func<LodeReaderOptions>? createOptions = null)
		=> Read(Encoding.UTF8.GetBytes(text), createOptions);

	/// <summary>Reads a document given as bytes.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="createOptions">Creates the options, or null for the defaults.</param>
	/// <returns>What the read returned.</returns>
	public static LodeReadOutcome Read(byte[] utf8, Func<LodeReaderOptions>? createOptions = null)
		=> Attempt(() => ReadCore(utf8, createOptions?.Invoke()));

	/// <summary>Reads a document and returns the bytes that the calling thread allocated while reading.</summary>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="createOptions">Creates the options, or null for the defaults.</param>
	/// <returns>What the read returned and the bytes allocated.</returns>
	public static (LodeReadOutcome Outcome, long Allocated) ReadMeasured(byte[] utf8, Func<LodeReaderOptions>? createOptions = null)
		=> Attempt(() =>
		{
			LodeReaderOptions? created = createOptions?.Invoke();
			long before = GC.GetAllocatedBytesForCurrentThread();
			LodeReadOutcome outcome = ReadCore(utf8, created);
			return (outcome, GC.GetAllocatedBytesForCurrentThread() - before);
		});

	/// <summary>Converts hexadecimal digits to bytes.</summary>
	/// <param name="hex">Pairs of hexadecimal digits.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Bytes(string hex)
		=> Convert.FromHexString(hex);

	private static LodeReadOutcome ReadCore(byte[] utf8, LodeReaderOptions? options)
	{
		Utf8LodeReader reader = new(utf8, options);
		LodeReadResult result = reader.ReadDocument();
		return new LodeReadOutcome(result, reader.Version, reader.Profile, reader.SchemaReference, reader.SchemaPin);
	}
}
