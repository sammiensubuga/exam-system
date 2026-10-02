using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

using ExamSystem.Web.Data;
using ExamSystem.Web.Models; 

namespace ExamSystem.Web.Controllers;

public class AccountController(
    UserManager<IdentityUser> userManager,
    SignInManager<IdentityUser> signInManager,
    ApplicationDbContext db) : Controller
{
    // Only these two roles are self-registrable. Admin is seed-only.
    private static readonly string[] AllowedSelfRegisterRoles = ["Teacher", "Student"];

    [HttpGet]
    public IActionResult Register()
    {
        return View(new RegisterViewModel());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!AllowedSelfRegisterRoles.Contains(model.Role))
        {
            ModelState.AddModelError(nameof(model.Role), "Please choose a valid role.");
        }

        if (model.Role == "Student" && string.IsNullOrWhiteSpace(model.RegistrationNumber))
        {
            ModelState.AddModelError(nameof(model.RegistrationNumber), "Registration number is required for students.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var user = new IdentityUser
        {
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true // no email sender configured; auto-confirm for this project
        };

        var result = await userManager.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }
            return View(model);
        }

        await userManager.AddToRoleAsync(user, model.Role);

        db.StudentProfiles.Add(new StudentProfile
        {
            UserId = user.Id,
            FullName = model.FullName.Trim(),
            // Only meaningful for students; l
            // eft null for a self-registered teacher.
            RegistrationNumber = model.Role == "Student" ? model.RegistrationNumber!.Trim() : null
        });
        await db.SaveChangesAsync();

        await signInManager.SignInAsync(user, isPersistent: false);

        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var result = await signInManager.PasswordSignInAsync(
            model.Email, model.Password, model.RememberMe, lockoutOnFailure: false);

        if (result.Succeeded)
        {
            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return Redirect(model.ReturnUrl);
            }
            return RedirectToAction("Index", "Home");
        }

        ModelState.AddModelError(string.Empty, "Invalid login attempt.");
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signInManager.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }
}