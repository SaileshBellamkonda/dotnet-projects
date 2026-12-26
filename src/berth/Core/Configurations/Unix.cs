// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Diagnostics.CodeAnalysis;

	using JetBrains.Annotations;

	/// <summary>
	/// Unix operating system.
	/// </summary>
	[PublicAPI]
	public sealed class Unix : IOperatingSystem
	{
		/// <summary>
		/// Represents the Unix file mode 600, which grants read and write permissions to the user and no permissions to the group and others.
		/// </summary>
		public const UnixFileModes FileMode600 =
			UnixFileModes.UserRead |
			UnixFileModes.UserWrite;

		/// <summary>
		/// Represents the Unix file mode 644, which grants read and write permissions to the user and read permissions to the group and others.
		/// </summary>
		public const UnixFileModes FileMode644 =
			UnixFileModes.UserRead |
			UnixFileModes.UserWrite |
			UnixFileModes.GroupRead |
			UnixFileModes.OtherRead;

		/// <summary>
		/// Represents the Unix file mode 666, which grants read and write permissions to the user, group, and others.
		/// </summary>
		public const UnixFileModes FileMode666 =
			UnixFileModes.UserRead |
			UnixFileModes.UserWrite |
			UnixFileModes.GroupRead |
			UnixFileModes.GroupWrite |
			UnixFileModes.OtherRead |
			UnixFileModes.OtherWrite;

		/// <summary>
		/// Represents the Unix file mode 700, which grants read, write, and execute permissions to the user, and no permissions to the group and others.
		/// </summary>
		public const UnixFileModes FileMode700 =
			UnixFileModes.UserRead |
			UnixFileModes.UserWrite |
			UnixFileModes.UserExecute;

		/// <summary>
		/// Represents the Unix file mode 755, which grants read, write, and execute permissions to the user, and read and execute permissions to the group and others.
		/// </summary>
		public const UnixFileModes FileMode755 =
			UnixFileModes.UserRead |
			UnixFileModes.UserWrite |
			UnixFileModes.UserExecute |
			UnixFileModes.GroupRead |
			UnixFileModes.GroupExecute |
			UnixFileModes.OtherRead |
			UnixFileModes.OtherExecute;

		/// <summary>
		/// Represents the Unix file mode 777, which grants read, write, and execute permissions to the user, group, and others.
		/// </summary>
		public const UnixFileModes FileMode777 =
			UnixFileModes.UserRead |
			UnixFileModes.UserWrite |
			UnixFileModes.UserExecute |
			UnixFileModes.GroupRead |
			UnixFileModes.GroupWrite |
			UnixFileModes.GroupExecute |
			UnixFileModes.OtherRead |
			UnixFileModes.OtherWrite |
			UnixFileModes.OtherExecute;

		static Unix()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Unix" /> class.
		/// </summary>
		[PublicAPI]
		public Unix()
		{
		}

		/// <summary>
		/// Gets the <see cref="IOperatingSystem" /> instance.
		/// </summary>
		public static IOperatingSystem Instance { get; }
			= new Unix();

		/// <inheritdoc />
		[return: NotNullIfNotNull(nameof(path))]
		public string? NormalizePath(string? path)
		{
			return path?.Replace('\\', '/');
		}
	}
}
