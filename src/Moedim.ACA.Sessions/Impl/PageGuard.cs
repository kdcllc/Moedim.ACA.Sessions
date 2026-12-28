namespace Moedim.ACA.Sessions.Impl;

/// <summary>
/// Stops a paging loop when the service repeats a <c>nextLink</c> or returns too many pages.
/// </summary>
internal sealed class PageGuard
{
    /// <summary>
    /// The maximum number of pages read by one listing.
    /// </summary>
    public const int MaxPages = 1000;

    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private int _pages;

    /// <summary>
    /// Records that a page was read and checks the link to the next page.
    /// </summary>
    /// <param name="nextLink">The link to the next page, or <see langword="null"/> on the last page.</param>
    /// <exception cref="InvalidOperationException">The link repeats or the page limit is reached.</exception>
    public void Next(Uri? nextLink)
    {
        _pages++;
        if (nextLink is null)
        {
            return;
        }

        if (_pages >= MaxPages)
        {
            throw new InvalidOperationException($"The listing returned more than {MaxPages} pages.");
        }

        if (!_seen.Add(nextLink.OriginalString))
        {
            throw new InvalidOperationException("The service returned a nextLink that was already followed.");
        }
    }
}
