using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DocumentAiGenerator.Controllers;

/// <summary>
/// Serves admin views (US4 - T032). API operations remain on AdminController.
/// </summary>
[Authorize(Roles = "Admin")]
[Route("Admin")]
public class AdminViewController : Controller
{
    /// <summary>
    /// Prompt management tree view (T032)
    /// GET /Admin/Prompts
    /// </summary>
    [HttpGet("Prompts")]
    public IActionResult Prompts()
    {
        ViewData["Title"] = "إدارة التعليمات - Prompt Management";
        return View("~/Views/Admin/Prompts.cshtml");
    }
}
