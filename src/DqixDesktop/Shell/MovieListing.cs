using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Dqix.Working
{
    /// <summary>
    /// The Movies page's list. It reads the build catalog - the same TEXTURE_EXPORT\files.csv the model
    /// index reads - through DqixMovieCensus, the same reader the headless movie proof uses, so the page
    /// and the proof cannot disagree about a row. No folder of the workspace is searched for .mods files:
    /// a movie the catalog does not name is not shown and not added. A catalog row whose file is missing
    /// or does not match the bytes the row records is a named difference, never a silent drop.
    /// </summary>
    public sealed class MovieListing
    {
        public string Workspace;
        public string Catalog;
        public List<DqixMovieResource> Movies = new List<DqixMovieResource>();
        /// <summary>One line per movie, in list order, with the facts a person needs to choose one.</summary>
        public List<string> Rows = new List<string>();
        /// <summary>Every catalog row that cannot be shown, in the reader's own words.</summary>
        public List<string> Differences = new List<string>();
        public int Frames;
        public double Seconds;
        public bool Truncated;

        // Reads the catalog of a prepared build. The workspace the application opens for its models is
        // the build folder, which holds TEXTURE_EXPORT, so the direct path is the normal one; a caller
        // that passes the workspace root is answered by DqixMovieCensus.FindCatalog without a file walk.
        public static MovieListing Read(string workspace, int limit, CancellationToken token)
        {
            if (String.IsNullOrEmpty(workspace)) throw new ArgumentNullException("workspace");
            MovieListing listing = new MovieListing();
            listing.Workspace = Path.GetFullPath(workspace);
            string tried;
            listing.Catalog = DqixMovieCensus.FindCatalog(listing.Workspace, out tried);
            if (String.IsNullOrEmpty(listing.Catalog))
            {
                listing.Differences.Add("no build catalog: looked in " + tried);
                return listing;
            }
            foreach (DqixMovieResource movie in DqixMovieCensus.Read(listing.Catalog, listing.Differences))
            {
                if (token.IsCancellationRequested) break;
                if (limit > 0 && listing.Movies.Count >= limit) { listing.Truncated = true; break; }
                listing.Movies.Add(movie);
                listing.Rows.Add(Row(movie));
                listing.Frames += movie.FrameCount;
                listing.Seconds += movie.DurationSeconds;
            }
            return listing;
        }

        // The page row: the facts a person chooses by, in an order a headless check can read back.
        public static string Row(DqixMovieResource movie)
        {
            if (movie == null) throw new ArgumentNullException("movie");
            return (movie.Id ?? "no id") + "  " + Path.GetFileName(movie.Path)
                + "  " + movie.FrameCount.ToString(CultureInfo.InvariantCulture) + " f"
                + "  " + movie.FrameRate.ToString("0.###", CultureInfo.InvariantCulture) + " fps"
                + "  " + movie.DurationText
                + "  " + movie.Container + " " + movie.Width.ToString(CultureInfo.InvariantCulture) + "x" + movie.Height.ToString(CultureInfo.InvariantCulture)
                + " " + movie.CodecName
                + "  " + (movie.Source ?? "");
        }

        public string SecondsText
        {
            get { return Seconds.ToString("0.###", CultureInfo.InvariantCulture); }
        }

        /// <summary>The one sentence the page shows under the list.</summary>
        public string Summary
        {
            get
            {
                if (String.IsNullOrEmpty(Catalog))
                    return "Movies: no build catalog (TEXTURE_EXPORT\\files.csv) under " + Workspace
                        + ". The list comes from the catalog, so no folder was searched for movie files.";
                if (Movies.Count == 0)
                    return "Movies: the build catalog " + Catalog + " lists no MODS movie"
                        + (Differences.Count == 0 ? "." : "; " + Differences.Count + " difference(s) named.");
                return "Movies: " + Movies.Count + " movie(s)" + (Truncated ? " (list capped)" : "")
                    + " from the build catalog " + Catalog + "; " + Frames.ToString(CultureInfo.InvariantCulture)
                    + " frame(s), " + SecondsText + " s"
                    + (Differences.Count == 0 ? "." : "; " + Differences.Count + " difference(s) named.");
            }
        }

        /// <summary>Which catalog was read, and every row that could not be shown.</summary>
        public string Detail()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Catalog: " + (String.IsNullOrEmpty(Catalog) ? "none found under " + Workspace : Catalog));
            text.AppendLine("Rows: " + Movies.Count.ToString(CultureInfo.InvariantCulture) + " movie(s) from the catalog, "
                + Frames.ToString(CultureInfo.InvariantCulture) + " frame(s), " + SecondsText + " s"
                + (Truncated ? "; the list is capped" : "") + ".");
            foreach (string difference in Differences) text.AppendLine("Difference: " + difference);
            return text.ToString();
        }
    }
}
