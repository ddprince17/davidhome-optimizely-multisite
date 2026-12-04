using Alloy.Models;
using EPiServer.Web.Mvc;
using Microsoft.AspNetCore.Mvc;

namespace Alloy.Controllers;

public class StartPageController : PageController<StartPage>
{
    public IActionResult Index(StartPage currentPage) => View(currentPage);
}

public class StandardPageController : PageController<StandardPage>
{
    public IActionResult Index(StandardPage currentPage) => View(currentPage);
}

public class ProductPageController : PageController<ProductPage>
{
    public IActionResult Index(ProductPage currentPage) => View(currentPage);
}
