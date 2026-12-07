
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MAJ_DB.Controllers
{
    [Authorize]
    public class ConfiguracionController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}
