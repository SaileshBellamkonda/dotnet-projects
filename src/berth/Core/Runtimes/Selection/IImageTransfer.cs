#nullable enable

using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Selection;

/// <summary>
/// An engine whose images can be written to a file.
/// </summary>
internal interface IImageSaver
{
	/// <summary>
	/// Writes an image to a tar file.
	/// </summary>
	/// <param name="reference">The image.</param>
	/// <param name="filePath">The file to write.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	Task SaveAsync(string reference, string filePath, CancellationToken cancellationToken = default);
}

/// <summary>
/// An engine that takes images from a file.
/// </summary>
internal interface IImageLoader
{
	/// <summary>
	/// Reads the images of a tar file.
	/// </summary>
	/// <param name="filePath">The file to read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
	Task LoadAsync(string filePath, CancellationToken cancellationToken = default);
}
