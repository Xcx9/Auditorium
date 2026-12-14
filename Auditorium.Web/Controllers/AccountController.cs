using Auditorium.Core.Authentication;
using Auditorium.Core.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
namespace Auditorium.Web.Controllers;
public class AccountController(AuthService auth) : Controller
{
    [HttpGet] public IActionResult Login(string? returnUrl) { ViewBag.ReturnUrl = returnUrl; return View("Form"); }
    [HttpGet] public IActionResult Register() { ViewBag.Register = true; return View("Form"); }
    [HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> Login(string? login, string? password, string? returnUrl) => await Complete(await auth.LoginAsync(login,password), false, returnUrl, login);
    [HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> Register(string? login, string? password) => await Complete(await auth.RegisterAsync(login,password), true, null, login);
    private async Task<IActionResult> Complete(AuthResult result, bool register, string? returnUrl, string? login)
    {
        if (!result.Succeeded) {
            ViewBag.Register = register; ViewBag.ReturnUrl = returnUrl; ViewBag.Login = login;
            ModelState.AddModelError("", result.Error switch { AuthError.InvalidLogin => AuthRules.LoginMessage, AuthError.InvalidPassword => AuthRules.PasswordMessage, AuthError.LoginTaken => "Логин уже занят.", _ => "Неверный логин или пароль." }); return View("Form");
        }
        var user = result.User!;
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Login) }, CookieAuthenticationDefaults.AuthenticationScheme)));
        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Home");
    }
    [HttpPost, ValidateAntiForgeryToken] public async Task<IActionResult> Logout() { await HttpContext.SignOutAsync(); return RedirectToAction("Index", "Home"); }
}
