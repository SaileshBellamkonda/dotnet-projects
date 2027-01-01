// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

// Loads order.schema.lode once and validates each document against its type "Order".
LodeSchemaLoadResult loaded = await LodeSchema.LoadAsync(
	await ReadAsync("order.schema.lode").ConfigureAwait(false),
	new LodeSchemaOptions { TypeName = "Order", SourceName = "order.schema.lode" }).ConfigureAwait(false);

if (loaded.Schema is not { } schema)
{
	Report(loaded.Diagnostics);
	return 1;
}

foreach (string name in new[] { "good.lode", "bad-fields.lode", "bad-rules.lode" })
{
	Heading(name);
	LodeReadResult result = await schema.ValidateAsync(await ReadAsync(name).ConfigureAwait(false), name).ConfigureAwait(false);
	Report(result.Diagnostics);

	// A valid document comes back with the defaults of the schema filled in.
	if (result.Document is { } order)
	{
		ArrayBufferWriter<byte> output = new();
		if (new LodeWriter(output).TryWrite(order, out _))
		{
			Console.Write(Encoding.UTF8.GetString(output.WrittenSpan));
		}
	}
}

return 0;

static void Heading(string title) => Console.WriteLine($"== {title}");

static Task<byte[]> ReadAsync(string name, CancellationToken cancellationToken = default)
	=> File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, name), cancellationToken);

static void Report(IReadOnlyList<LodeDiagnostic> diagnostics)
{
	foreach (LodeDiagnostic diagnostic in diagnostics)
	{
		string path = string.IsNullOrEmpty(diagnostic.Path) ? string.Empty : $"{diagnostic.Path}: ";
		Console.WriteLine(string.Create(
			CultureInfo.InvariantCulture,
			$"{diagnostic.Source}:{diagnostic.Line}:{diagnostic.Column} {diagnostic.Code} {path}{diagnostic.Message}"));
	}
}
