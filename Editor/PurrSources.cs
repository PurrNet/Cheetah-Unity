using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PurrNet.Cheetah.Editor
{
    // A compile's scripts as they were when it started, by their write times
    sealed class PurrSources
    {
        readonly Dictionary<string, DateTime> written;

        internal PurrSources(IEnumerable<string> paths)
        {
            written = paths.Select(path => Path.Combine(PurrSettings.ProjectFolder, path)).Distinct().ToDictionary(path => path, File.GetLastWriteTimeUtc);
        }

        internal bool Unchanged => written.All(source => File.GetLastWriteTimeUtc(source.Key) == source.Value);
    }
}
