using CodeRoom.Api.Auth;
using CodeRoom.Api.Contracts;
using CodeRoom.Infrastructure.Rooms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CodeRoom.Api.Controllers;

/// <summary>
/// A room's files and folders (spec FR9). Reading needs access to the room; every change needs
/// the Owner or Editor role. A null parentId / folderId means the top level of the room.
/// </summary>
[ApiController]
[Route("api/rooms/{roomId:guid}")]
[Authorize]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class RoomFilesController(FileTreeService tree) : ControllerBase
{
    /// <summary>All folders and files of the room (without file contents), sorted by path.</summary>
    [HttpGet("tree")]
    [ProducesResponseType<RoomTree>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RoomTree>> GetTree(Guid roomId, CancellationToken ct) =>
        Ok(await tree.GetTreeAsync(roomId, User.GetUserId(), ct));

    // ---------------- Folders ----------------

    [HttpPost("folders")]
    [ProducesResponseType<FolderItem>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FolderItem>> CreateFolder(Guid roomId, CreateFolderRequest request, CancellationToken ct)
    {
        var folder = await tree.CreateFolderAsync(roomId, User.GetUserId(), request.ParentId, request.Name, ct);
        return StatusCode(StatusCodes.Status201Created, folder);
    }

    [HttpPatch("folders/{folderId:guid}")]
    [ProducesResponseType<FolderItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FolderItem>> RenameFolder(Guid roomId, Guid folderId, RenameRequest request, CancellationToken ct) =>
        Ok(await tree.RenameFolderAsync(roomId, User.GetUserId(), folderId, request.Name, ct));

    [HttpPost("folders/{folderId:guid}/move")]
    [ProducesResponseType<FolderItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FolderItem>> MoveFolder(Guid roomId, Guid folderId, MoveFolderRequest request, CancellationToken ct) =>
        Ok(await tree.MoveFolderAsync(roomId, User.GetUserId(), folderId, request.ParentId, ct));

    /// <summary>Delete the folder and everything inside it.</summary>
    [HttpDelete("folders/{folderId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeleteFolder(Guid roomId, Guid folderId, CancellationToken ct)
    {
        await tree.DeleteFolderAsync(roomId, User.GetUserId(), folderId, ct);
        return NoContent();
    }

    // ---------------- Files ----------------

    [HttpPost("files")]
    [ProducesResponseType<FileContent>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FileContent>> CreateFile(Guid roomId, CreateFileRequest request, CancellationToken ct)
    {
        var file = await tree.CreateFileAsync(roomId, User.GetUserId(), request.FolderId, request.Name, request.Content, ct);
        return CreatedAtAction(nameof(GetFile), new { roomId, fileId = file.Id }, file);
    }

    /// <summary>One file with its content.</summary>
    [HttpGet("files/{fileId:guid}")]
    [ProducesResponseType<FileContent>(StatusCodes.Status200OK)]
    public async Task<ActionResult<FileContent>> GetFile(Guid roomId, Guid fileId, CancellationToken ct) =>
        Ok(await tree.GetFileAsync(roomId, User.GetUserId(), fileId, ct));

    [HttpPatch("files/{fileId:guid}")]
    [ProducesResponseType<FileContent>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FileContent>> RenameFile(Guid roomId, Guid fileId, RenameRequest request, CancellationToken ct) =>
        Ok(await tree.RenameFileAsync(roomId, User.GetUserId(), fileId, request.Name, ct));

    [HttpPost("files/{fileId:guid}/move")]
    [ProducesResponseType<FileContent>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FileContent>> MoveFile(Guid roomId, Guid fileId, MoveFileRequest request, CancellationToken ct) =>
        Ok(await tree.MoveFileAsync(roomId, User.GetUserId(), fileId, request.FolderId, ct));

    /// <summary>Replace the file's text (the editor's save until real-time editing is in place).</summary>
    [HttpPut("files/{fileId:guid}/content")]
    [ProducesResponseType<FileContent>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [RequestSizeLimit(4 * 1024 * 1024)] // 1 MiB of text can take up to ~4 MB as escaped JSON
    public async Task<ActionResult<FileContent>> UpdateContent(Guid roomId, Guid fileId, UpdateFileContentRequest request, CancellationToken ct) =>
        Ok(await tree.UpdateContentAsync(roomId, User.GetUserId(), fileId, request.Content, ct));

    [HttpDelete("files/{fileId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeleteFile(Guid roomId, Guid fileId, CancellationToken ct)
    {
        await tree.DeleteFileAsync(roomId, User.GetUserId(), fileId, ct);
        return NoContent();
    }
}
