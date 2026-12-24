// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// The records of one lifecycle source, ready to be asked about a device. The dates of the rows of one piece of hardware are put together while the index is
/// built, so a question costs the same however many rows a source has for a model.
/// </summary>
internal sealed class LifecycleRecordIndex
{
	private readonly Dictionary<string, LifecycleDates> _byPartNumber = new(StringComparer.Ordinal);

	// Every row of a model, which speaks for a device that names no part number.
	private readonly Dictionary<(string Manufacturer, string Model), LifecycleDates> _byModel = [];

	// The rows of a model that name no part, which alone speak for a device whose part number no row has.
	private readonly Dictionary<(string Manufacturer, string Model), LifecycleDates> _byModelOfAnyPart = [];

	/// <summary>Initializes a new instance of the <see cref="LifecycleRecordIndex"/> class.</summary>
	/// <param name="source">The name of the source.</param>
	/// <param name="records">Its records.</param>
	public LifecycleRecordIndex(string source, IEnumerable<DeviceLifecycleRecord> records)
	{
		Source = source;
		foreach (DeviceLifecycleRecord record in records)
		{
			string? partNumber = Key(record.PartNumber);
			if (partNumber is not null)
			{
				Add(_byPartNumber, partNumber, record);
			}

			if (Key(record.Manufacturer) is { } manufacturer && Key(record.Model) is { } model)
			{
				Add(_byModel, (manufacturer, model), record);
				if (partNumber is null)
				{
					Add(_byModelOfAnyPart, (manufacturer, model), record);
				}
			}
		}
	}

	/// <summary>Gets the name of the source.</summary>
	public string Source { get; }

	/// <summary>Gets the form of a text in which two texts are compared: without the space around it and ignoring case.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The form, or <see langword="null"/> for a text that is missing or blank.</returns>
	public static string? Key(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToUpperInvariant();

	/// <summary>Finds what the source says about a piece of hardware, by part number and else by manufacturer and model.</summary>
	/// <param name="partNumber">The part number of the device, as <see cref="Key"/> gives it.</param>
	/// <param name="manufacturer">The manufacturer of the device, in the same form.</param>
	/// <param name="model">The model of the device, in the same form.</param>
	/// <returns>The dates, or <see langword="null"/> when no record matches.</returns>
	public LifecycleDates? Find(string? partNumber, string? manufacturer, string? model)
	{
		if (partNumber is not null && _byPartNumber.TryGetValue(partNumber, out LifecycleDates? byPart))
		{
			return byPart;
		}

		if (manufacturer is null || model is null)
		{
			return null;
		}

		return (partNumber is null ? _byModel : _byModelOfAnyPart).GetValueOrDefault((manufacturer, model));
	}

	private static void Add<TKey>(Dictionary<TKey, LifecycleDates> index, TKey key, DeviceLifecycleRecord record)
		where TKey : notnull
	{
		if (index.TryGetValue(key, out LifecycleDates? dates))
		{
			dates.Add(record);
		}
		else
		{
			index.Add(key, new LifecycleDates(record));
		}
	}
}
