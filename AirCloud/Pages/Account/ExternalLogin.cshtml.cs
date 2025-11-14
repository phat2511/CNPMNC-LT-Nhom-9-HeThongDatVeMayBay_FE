using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AirCloud.Pages.Account
{
    public class ExternalLoginModel : PageModel
    {
        public IActionResult OnPost(string provider, string? returnUrl = "/")
        {
            var props = new AuthenticationProperties { RedirectUri = Url.Page("/Account/ExternalLoginCallback", new { returnUrl }) };
            return Challenge(props, provider);
        }
    }
}