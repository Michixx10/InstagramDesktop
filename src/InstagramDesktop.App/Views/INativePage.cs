using Windows.Foundation;

namespace InstagramDesktop.App.Views;

/// <summary>A page that shows Instagram's content without the website.</summary>
public interface INativePage
{
    /// <summary>False while something else covers the page or the window is minimized, so no video plays unseen.</summary>
    bool IsOnScreen { get; set; }

    /// <summary>What pressing the page's own sidebar item does.</summary>
    void GoToTopOrRefresh();

    /// <summary>Closes whatever is open on top of the page. Returns false if there was nothing.</summary>
    bool CloseTop();

    /// <summary>Where the middle of the page's main column is when the page has this size.</summary>
    double MiddleAt(Size size) => size.Width / 2;
}
