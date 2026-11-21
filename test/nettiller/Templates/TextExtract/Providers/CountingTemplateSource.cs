// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// An <see cref="ITemplateSource"/> over named texts that records which resources were opened and how often the names were read, so that a test can tell whether a provider touched the source at all.
/// </summary>
internal sealed class CountingTemplateSource : ITemplateSource
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, string> _files;
	private readonly List<string> _opened = [];
	private int _nameReads;
	private int _failNextNameRead;

	/// <summary>Initializes a new instance of the <see cref="CountingTemplateSource"/> class.</summary>
	/// <param name="files">The resources, by name; the text of each is stored with LF line endings.</param>
	internal CountingTemplateSource(IReadOnlyDictionary<string, string> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		_files = files.ToDictionary(static file => file.Key, static file => SampleTemplates.Lf(file.Value), StringComparer.Ordinal);
	}

	/// <summary>Gets the number of times <see cref="Names"/> was read.</summary>
	internal int NameReads => Volatile.Read(ref _nameReads);

	/// <summary>Gets the names of the resources that were opened, in order, one entry for each call of <see cref="Open"/>.</summary>
	internal IReadOnlyList<string> Opened
	{
		get
		{
			lock (_gate)
			{
				return [.. _opened];
			}
		}
	}

	/// <summary>Makes the next read of <see cref="Names"/> fail with an <see cref="IOException"/>; the read after it works again.</summary>
	internal void FailNextNameRead() => Volatile.Write(ref _failNextNameRead, 1);

	/// <inheritdoc/>
	/// <exception cref="IOException">The names cannot be read: <see cref="FailNextNameRead"/> was called.</exception>
	public IReadOnlyCollection<string> Names
	{
		get
		{
			_ = Interlocked.Increment(ref _nameReads);
			if (Interlocked.Exchange(ref _failNextNameRead, 0) == 1)
			{
				throw new IOException("The names of the source cannot be read.");
			}

			return [.. _files.Keys];
		}
	}

	/// <inheritdoc/>
	public Stream Open(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (!_files.TryGetValue(name, out string? text))
		{
			throw new FileNotFoundException("The source holds no resource of that name.", name);
		}

		lock (_gate)
		{
			_opened.Add(name);
		}

		return new MemoryStream(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
	}
}
