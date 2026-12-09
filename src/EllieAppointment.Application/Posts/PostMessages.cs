namespace EllieAppointment.Application.Posts;

/// <summary>Refusals shared by the posts handler and its store.</summary>
public static class PostMessages
{
    public const string NotFound = "That post no longer exists. Reload the page.";
    public const string ChangedElsewhere = "This post was changed in another window or by someone else. Reload the page and make your change again.";
}
