// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Containers
{
	using System;

	public sealed class ResourceReaperException : Exception
	{
		public ResourceReaperException(string message)
			: base(message)
		{
		}
	}
}
