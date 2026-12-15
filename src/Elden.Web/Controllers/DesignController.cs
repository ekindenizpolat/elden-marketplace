using Microsoft.AspNetCore.Mvc;

namespace Elden.Web.Controllers;

/// <summary>
/// Tasarım sistemi doğrulama sayfası (/tasarim). Nocturne'ün bütün bileşen sınıflarını
/// tek sayfada basar; üretim ortamında kapalıdır.
/// </summary>
[Route("tasarim")]
public class DesignController(IWebHostEnvironment environment) : Controller
{
    [HttpGet("")]
    public IActionResult Index()
    {
        if (!environment.IsDevelopment())
        {
            return NotFound();
        }

        return View();
    }
}
