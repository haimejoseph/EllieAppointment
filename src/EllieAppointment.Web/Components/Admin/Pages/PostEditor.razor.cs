using System.Globalization;
using EllieAppointment.Application.Files;
using EllieAppointment.Application.Posts;
using EllieAppointment.Domain;
using EllieAppointment.Domain.Posts;
using EllieAppointment.Web.Posts;
using EllieAppointment.Web.Site;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;

namespace EllieAppointment.Web.Components.Admin.Pages;

/// <summary>
/// Writes one post: its title and text, publishing, and its pictures, next to a preview of the saved post in the
/// business's design. Pictures are saved at once; the text only with Save or Publish.
/// </summary>
public partial class PostEditor
{
    [Parameter]
    public Guid? PostId { get; set; }

    [Inject]
    private PostsHandler Handler { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private IDialogService Dialogs { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    private PostDetails? _post;
    private bool _loaded;
    private string? _error;
    private string? _message;
    private string _title = "";
    private string _body = "";
    private string _savedTitle = "";
    private string _savedBody = "";
    private readonly Dictionary<Guid, string> _altTexts = [];
    private List<string> _uploadProblems = [];
    private bool _busy;
    private bool _phoneWidth;
    private int _revision;

    private bool IsPublished => _post?.Status == PostStatus.Published;

    private bool IsChanged => _title != _savedTitle || _body != _savedBody;

    private string SiteAddress => SiteAreas.Post(_post!.Slug);

    private string PreviewUrl => $"{PostPreviewEndpoints.Preview(_post!.Id)}?r={_revision.ToString(CultureInfo.InvariantCulture)}";

    protected override async Task OnParametersSetAsync()
    {
        (_error, _message, _uploadProblems) = (null, null, []);
        if (PostId is { } postId)
        {
            await LoadAsync(postId, withText: true);
        }
        else
        {
            _post = null;
            _error = await Handler.CheckAccessAsync(CancellationToken.None);
            (_title, _body, _savedTitle, _savedBody) = ("", "", "", "");
        }

        _loaded = true;
    }

    /// <param name="postId">The post.</param>
    /// <param name="withText">Also replace the title and text being edited, which keeps unsaved text otherwise.</param>
    private async Task LoadAsync(Guid postId, bool withText)
    {
        var loaded = await Handler.GetAsync(postId, CancellationToken.None);
        if (!loaded.Succeeded)
        {
            (_post, _error) = (null, loaded.Error);
            return;
        }

        _post = loaded.Value!;
        (_savedTitle, _savedBody) = (_post.Title, _post.Body ?? "");
        if (withText)
        {
            (_title, _body) = (_savedTitle, _savedBody);
        }

        _altTexts.Clear();
        _revision++;
    }

    private string AltTextOf(PostImageDetails image) => _altTexts.TryGetValue(image.Id, out var text) ? text : image.AltText ?? "";

    private static string SizeText(long bytes) => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024d:0} KB");

    private async Task CreateAsync()
    {
        await RunAsync(async () =>
        {
            var created = await Handler.CreateAsync(new PostInput(_title, _body), CancellationToken.None);
            if (created.Succeeded)
            {
                Snackbar.Add("The draft was saved. You can add pictures now.", Severity.Success);
                Navigation.NavigateTo(PostPreviewEndpoints.Editor(created.Value), replace: true);
            }

            return created;
        });
    }

    private Task SaveAsync() => ChangeAsync(SaveTextAsync, IsPublished ? "Your changes are on your site." : "The draft was saved.", withText: true);

    /// <summary>Saves the text first when it changed, so what is published is what the owner sees.</summary>
    private Task PublishAsync() => ChangeAsync(async () =>
    {
        var saved = IsChanged ? await SaveTextAsync() : Result.Success;
        return saved.Succeeded ? await Handler.PublishAsync(_post!.Id, CancellationToken.None) : saved;
    }, "The post is on your site.", withText: true);

    private async Task UnpublishAsync()
    {
        var message = "The post will be taken off your site and kept here as a draft. Its address stays the same.";
        if (await Dialogs.ShowMessageBoxAsync("Unpublish post?", message, yesText: "Unpublish", cancelText: "Cancel") == true)
        {
            await ChangeAsync(() => Handler.UnpublishAsync(_post!.Id, CancellationToken.None), "The post is a draft again.");
        }
    }

    private async Task DeleteAsync()
    {
        var message = $"{_post!.Title} and its {_post.Images.Count} pictures will be deleted for good.";
        if (await Dialogs.ShowMessageBoxAsync("Delete post?", message, yesText: "Delete", cancelText: "Cancel") != true)
        {
            return;
        }

        await RunAsync(async () =>
        {
            var deleted = await Handler.DeleteAsync(_post.Id, CancellationToken.None);
            if (deleted.Succeeded)
            {
                Snackbar.Add("The post was deleted.", Severity.Success);
                Navigation.NavigateTo(PostPreviewEndpoints.Root);
            }

            return deleted;
        });
    }

    private async Task PicturesChosenAsync(IReadOnlyList<IBrowserFile>? chosen)
    {
        if (chosen is null || chosen.Count == 0 || _post is null)
        {
            return;
        }

        _busy = true;
        _uploadProblems = [];
        try
        {
            foreach (var file in chosen)
            {
                if (await AddPictureAsync(file) is { } problem)
                {
                    _uploadProblems.Add($"{file.Name}: {problem}");
                }
            }

            await LoadAsync(_post.Id, withText: false);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <returns>Null when the picture was added, otherwise why not.</returns>
    private async Task<string?> AddPictureAsync(IBrowserFile file)
    {
        if (file.Size > PostSettings.MaxUploadBytes)
        {
            return $"{PostsHandler.PictureRule} This one is {file.Size / 1024d / 1024d:0.0} MB.";
        }

        try
        {
            await using var stream = file.OpenReadStream(PostSettings.MaxUploadBytes + 1);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            var added = await Handler.AddImageAsync(_post!.Id, new UploadedFile(file.Name, buffer.ToArray()), CancellationToken.None);
            return added.Error;
        }
        catch (IOException)
        {
            return PostsHandler.PictureRule;
        }
    }

    private Task SaveAltTextAsync(PostImageDetails image) =>
        ChangeAsync(() => Handler.SetImageAltTextAsync(_post!.Id, image.Id, AltTextOf(image), CancellationToken.None), "The description was saved.");

    private Task MoveAsync(PostImageDetails image, int direction) =>
        ChangeAsync(() => Handler.MoveImageAsync(_post!.Id, image.Id, direction, CancellationToken.None), null);

    private Task SetCoverAsync(Guid? imageId) =>
        ChangeAsync(() => Handler.SetCoverAsync(_post!.Id, imageId, CancellationToken.None), imageId is null ? "The post has no cover picture now." : "The cover picture was changed.");

    private async Task RemovePictureAsync(PostImageDetails image)
    {
        if (await Dialogs.ShowMessageBoxAsync("Remove picture?", "The picture will be deleted from this post.", yesText: "Remove", cancelText: "Cancel") == true)
        {
            await ChangeAsync(() => Handler.RemoveImageAsync(_post!.Id, image.Id, CancellationToken.None), "The picture was removed.");
        }
    }

    private Task<Result> SaveTextAsync() => Handler.SaveAsync(_post!.Id, new PostInput(_title, _body), CancellationToken.None);

    /// <summary>Runs a change to the saved post, then reloads it for the editor and the preview.</summary>
    /// <param name="change">The change.</param>
    /// <param name="success">Shown when it worked, or null for nothing.</param>
    /// <param name="withText">Also reload the title and text, after saving them.</param>
    private Task ChangeAsync(Func<Task<Result>> change, string? success, bool withText = false) => RunAsync(async () =>
    {
        var result = await change();
        if (result.Succeeded && success is not null)
        {
            Snackbar.Add(success, Severity.Success);
        }

        await LoadAsync(_post!.Id, withText: withText && result.Succeeded);
        return result;
    });

    private async Task RunAsync(Func<Task<Result>> action)
    {
        _busy = true;
        _message = null;
        try
        {
            var result = await action();
            _message = result.Error;
        }
        finally
        {
            _busy = false;
        }
    }
}
