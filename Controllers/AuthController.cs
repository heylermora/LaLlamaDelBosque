using LaLlamaDelBosque.Models;
using LaLlamaDelBosque.Interfaces;
using LaLlamaDelBosque.Utils;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace LaLlamaDelBosque.Controllers;

[AllowAnonymous]
public class AuthController: Controller
{
    private AuthModel _auth;
    private readonly IJsonRepository _repository;
    private readonly TimeProvider _timeProvider;

    public AuthController(IJsonRepository repository, TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _auth = GetAuth();
    }

    public IActionResult Index()
    {
        return View();
    }

    [HttpPost]
    public async Task<IActionResult> Index(string email, string password, [FromQuery] string? returnUrl)
    {

        var auth = LogIn(email, password);

        if(auth == null)
        {
            ViewData["MENSAJE"] = "No tienes las credenciales correctas.";
            return View();
        }
        else
        {
            ClaimsIdentity identity = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
            Claim claimUserName = new Claim(ClaimTypes.Name, auth.Name);
            Claim claimUserId = new Claim("Id", auth.Id.ToString());
            Claim claimUserEmail = new Claim("Email", auth.Email);

            identity.AddClaim(claimUserName);
            identity.AddClaim(claimUserId);
            identity.AddClaim(claimUserEmail);

            ClaimsPrincipal user = new ClaimsPrincipal(identity);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, user, new AuthenticationProperties
            {
                ExpiresUtc = _timeProvider.GetUtcNow().AddMinutes(120)
            });

            if(Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

    }

    public async Task<IActionResult> LogOut()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Auth");
    }

    private AuthModel? LogIn(string email, string password)
    {
        var auth = _auth.Email == email && _auth.Password == password ? _auth : null;

        return auth;
    }

    private AuthModel GetAuth()
    {
        var auth = _repository.Read<AuthModel>("Auth", new AuthModel());
        return auth;
    }

    //private AuthModel GetAuth()
    //{
    //	var auth = new AuthModel
    //	{
    //		Id = Convert.ToInt32(Environment.GetEnvironmentVariable("AUTH_ID") ?? "0"),
    //		Password = Environment.GetEnvironmentVariable("AUTH_PASSWORD") ?? string.Empty,
    //		Email = Environment.GetEnvironmentVariable("AUTH_EMAIL") ?? string.Empty,
    //		Salt = Environment.GetEnvironmentVariable("AUTH_SALT") ?? string.Empty,
    //		Name = Environment.GetEnvironmentVariable("AUTH_NAME") ?? string.Empty,
    //		LastName = Environment.GetEnvironmentVariable("AUTH_LASTNAME") ?? string.Empty
    //	};

    //	return auth;
    //}

}
