using AirCloud.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace AirCloud.Pages.Account
{
    public class ExternalLoginCallbackModel : PageModel
    {
        private readonly AirCloudContext _db;
        public ExternalLoginCallbackModel(AirCloudContext db) { _db = db; }

        public async Task<IActionResult> OnGetAsync(string? returnUrl = "/")
        {
            var result = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
            var principal = result?.Principal ?? HttpContext.User;

            var email = principal.FindFirstValue(ClaimTypes.Email);
            var name = principal.Identity?.Name ?? email?.Split('@')[0] ?? "user";
            if (string.IsNullOrWhiteSpace(email)) return RedirectToPage("/Account/Login");

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == email);
            if (user == null)
            {
                user = new Models.Account
                {
                    Username = name.Replace(" ", "").ToLowerInvariant(),
                    Email = email,
                    FullName = name,
                    RoleId = 1,
                    CreatedAt = DateTime.UtcNow,
                    IsEmailConfirmed = true
                };
                _db.Accounts.Add(user);
                await _db.SaveChangesAsync();
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.AccountId.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.RoleId==2 ? "Admin" : "User")
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));

            // Xóa cookie external nếu có
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

            return LocalRedirect(string.IsNullOrWhiteSpace(returnUrl) ? "/" : returnUrl);
        }
    }
}