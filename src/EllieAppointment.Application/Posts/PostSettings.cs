namespace EllieAppointment.Application.Posts;

/// <summary>Limits of the Posts module, from the <c>Posts</c> settings section.</summary>
/// <param name="MaxImagesPerPost">How many pictures one post may have.</param>
/// <param name="StorageMegabytes">The space for a client's post pictures, unless the super-admin set another for that client.</param>
/// <param name="UploadsPerMinute">How many pictures one client may upload in a minute.</param>
public sealed record PostSettings(int MaxImagesPerPost = 10, int StorageMegabytes = 200, int UploadsPerMinute = 20)
{
    /// <summary>The hard limit on one uploaded picture, before it is resized.</summary>
    public const int MaxUploadBytes = 2 * 1024 * 1024;

    public long StorageBytesFor(PostModule module) => (module.StorageMegabytes ?? StorageMegabytes) * 1024L * 1024L;
}
