using AirCloud.Data;
using AirCloud.Models;
using AirCloud.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace AirCloud.Controllers.Api
{
    [ApiController]
    [Route("api/[controller]")]
    public class AccountApiController : ControllerBase
    {
        private readonly AirCloudContext _db;
        private readonly IPasswordHasher<Account> _hasher;

        public AccountApiController(AirCloudContext db, IPasswordHasher<Account> hasher)
        {
            _db = db;
            _hasher = hasher;
        }

        [HttpPost("register")]
        [AllowAnonymous]
        public async Task<IActionResult> Register(RegisterRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!PasswordPolicy.IsValid(model.Password))
                return BadRequest(new { message = "Mật khẩu không đạt yêu cầu." });

            // Kiểm tra tuổi 18
            var age = DateTime.Today.Year - model.DateOfBirth.Year;
            if (model.DateOfBirth.Date > DateTime.Today.AddYears(-age)) age--;
            if (age < 18)
                return BadRequest(new { message = "Bạn phải đủ 18 tuổi để đăng ký." });

            if (!model.AcceptTerms || !model.AcceptPrivacy)
                return BadRequest(new { message = "Bạn phải đồng ý với điều khoản và chính sách bảo mật." });

            if (await _db.Accounts.AnyAsync(a => a.Username == model.Username))
                return Conflict(new { field = "Username", message = "Username đã tồn tại." });
            if (await _db.Accounts.AnyAsync(a => a.Email == model.Email))
                return Conflict(new { field = "Email", message = "Email đã tồn tại." });
            if (await _db.Accounts.AnyAsync(a => a.Phone == model.Phone))
                return Conflict(new { field = "Phone", message = "Số điện thoại đã tồn tại." });

            var account = new Account
            {
                Username = model.Username,
                Email = model.Email,
                FullName = model.FullName,
                Phone = model.Phone,
                DateOfBirth = DateOnly.FromDateTime(model.DateOfBirth),
                RoleId = 1, // User
                CreatedAt = DateTime.UtcNow
            };
            account.PasswordHash = _hasher.HashPassword(account, model.Password);

            _db.Accounts.Add(account);
            await _db.SaveChangesAsync();

            return Ok(new { message = "Đăng ký thành công", accountId = account.AccountId });
        }

        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequest model, [FromServices] Services.IEmailSender emailSender, [FromServices] Services.ISmsSender smsSender)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var user = await _db.Accounts.Include(a => a.Role)
                .FirstOrDefaultAsync(a => a.Username == model.UsernameOrEmail || a.Email == model.UsernameOrEmail);
            if (user == null) return Unauthorized(new { message = "Sai thông tin đăng nhập" });
            if (user.IsLocked == true) return StatusCode(403, new { message = "Tài khoản đã bị khóa" });

            var verify = _hasher.VerifyHashedPassword(user, user.PasswordHash, model.Password);
            if (verify == PasswordVerificationResult.Failed)
                return Unauthorized(new { message = "Sai thông tin đăng nhập" });

            // Nếu bật 2FA -> gửi mã và yêu cầu xác minh
            if (user.IsTwoFactorEnabled == true)
            {
                var code = new Random().Next(100000, 999999).ToString();
                _db.Otps.Add(new Otp
                {
                    AccountId = user.AccountId,
                    Destination = user.Email,
                    Purpose = "LOGIN",
                    Code = code,
                    CreatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(5),
                    IsUsed = false
                });
                await _db.SaveChangesAsync();

                // Gửi qua email luôn; nếu có số điện thoại, gửi thêm SMS
                await emailSender.SendAsync(user.Email, "Mã đăng nhập 2 bước AirCloud", $"Mã của bạn: <b>{code}</b> (5 phút).");
                if (!string.IsNullOrWhiteSpace(user.Phone))
                    await smsSender.SendAsync(user.Phone!, $"AirCloud 2FA code: {code}");

                return StatusCode(206, new { requires2FA = true, message = "Đã gửi mã xác minh. Vui lòng nhập mã để hoàn tất đăng nhập." });
            }

            user.LastLoginAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            var roleName = (user.RoleId == 2) ? "Admin" : "User";
            return Ok(new
            {
                user.AccountId,
                user.Username,
                user.Email,
                user.FullName,
                Role = roleName,
                user.LoyaltyPoints,
                user.IsEmailConfirmed,
                user.IsTwoFactorEnabled
            });
        }
        [HttpPost("login-2fa-verify")]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyLogin2FA([FromBody] TwoFactorLoginRequest req)
        {
            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Username == req.UsernameOrEmail || a.Email == req.UsernameOrEmail);
            if (user == null) return Unauthorized(new { message = "Sai thông tin đăng nhập" });

            var otp = await _db.Otps.Where(o => o.AccountId == user.AccountId && o.Purpose == "LOGIN" && o.IsUsed == false)
                .OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync();

            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow || !string.Equals(otp.Code, req.Code))
                return BadRequest(new { message = "Mã không hợp lệ/đã hết hạn." });

            otp.IsUsed = true;
            user.LastLoginAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            var roleName = (user.RoleId == 2) ? "Admin" : "User";
            return Ok(new
            {
                user.AccountId,
                user.Username,
                user.Email,
                user.FullName,
                Role = roleName,
                user.LoyaltyPoints,
                user.IsEmailConfirmed,
                user.IsTwoFactorEnabled
            });
        }
        [HttpPost("forgot-password")]
        [AllowAnonymous]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest model, [FromServices] Services.IEmailSender emailSender)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == model.Email);
            // Luôn trả OK để tránh lộ email
            if (user != null)
            {
                var now = DateTime.UtcNow;

                // Rate limit 60s theo OTP gần nhất của RESET
                var last = await _db.Otps
                    .Where(o => o.AccountId == user.AccountId && o.Purpose == "RESET")
                    .OrderByDescending(o => o.CreatedAt)
                    .FirstOrDefaultAsync();

                if (last != null && last.CreatedAt.HasValue && (now - last.CreatedAt.Value).TotalSeconds < 60)
                {
                    return Ok(new { message = "Nếu email tồn tại, chúng tôi đã gửi mã xác minh." });
                }

                // Vô hiệu hóa OTP RESET chưa dùng trước đó
                var pendings = await _db.Otps
                    .Where(o => o.AccountId == user.AccountId && o.Purpose == "RESET" && o.IsUsed == false)
                    .ToListAsync();
                foreach (var p in pendings) p.IsUsed = true;

                // Tạo mã mới
                var code = new Random().Next(100000, 999999).ToString();
                _db.Otps.Add(new Otp
                {
                    AccountId = user.AccountId,
                    Destination = user.Email,
                    Purpose = "RESET",
                    Code = code,
                    CreatedAt = now,
                    ExpiresAt = now.AddMinutes(10),
                    IsUsed = false
                });
                await _db.SaveChangesAsync();

                await emailSender.SendAsync(user.Email, "Mã đặt lại mật khẩu AirCloud",
                    $"Mã xác minh đặt lại mật khẩu của bạn là: <b>{code}</b> (hiệu lực 10 phút).");
            }
            return Ok(new { message = "Nếu email tồn tại, chúng tôi đã gửi mã xác minh." });
        }
        [HttpPost("reset-password")]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!PasswordPolicy.IsValid(model.Password))
                return BadRequest(new { message = "Mật khẩu không đạt yêu cầu." });

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.Email == model.Email);
            if (user == null) return Ok(new { message = "Đặt lại mật khẩu thành công." }); // không tiết lộ

            var otp = await _db.Otps.Where(o => o.AccountId == user.AccountId && o.Purpose == "RESET" && o.IsUsed == false)
                .OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync();

            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow || !string.Equals(otp.Code, model.Token?.Trim(), StringComparison.Ordinal))
                return BadRequest(new { message = "Mã xác minh không hợp lệ/đã hết hạn." });
            otp.IsUsed = true;
            user.PasswordHash = _hasher.HashPassword(user, model.Password);
            await _db.SaveChangesAsync();

            return Ok(new { message = "Đặt lại mật khẩu thành công." });
        }

        [HttpGet("profile")]
        [Authorize]
        public async Task<IActionResult> Profile()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();

            var user = await _db.Accounts
                .Include(a => a.Role)
                .Include(a => a.MembershipTier)
                .FirstOrDefaultAsync(a => a.AccountId == id);
            if (user == null) return NotFound();

            return Ok(new ProfileResponse
            {
                AccountId = user.AccountId,
                Username = user.Username,
                Email = user.Email,
                FullName = user.FullName,
                Phone = user.Phone,
                DateOfBirth = user.DateOfBirth,
                Role = user.Role?.RoleName ?? (user.RoleId == 2 ? "Admin" : "User"),
                LoyaltyPoints = user.LoyaltyPoints,
                MembershipTier = user.MembershipTier?.Name,
                CreatedAt = user.CreatedAt,
                IsEmailConfirmed = user.IsEmailConfirmed,
                IsTwoFactorEnabled = user.IsTwoFactorEnabled,
                LastLoginAt = user.LastLoginAt,
                IsLocked = user.IsLocked
            });
        }

        [HttpPut("profile")]
        [Authorize]
        public async Task<IActionResult> UpdateProfile(UpdateProfileRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (user == null) return NotFound();

            // Kiểm tra tuổi 18+
            if (model.DateOfBirth.HasValue)
            {
                var today = DateOnly.FromDateTime(DateTime.Today);
                var dob = model.DateOfBirth.Value;
                var age = today.Year - dob.Year;
                if (dob > today.AddYears(-age)) age--;
                if (age < 18)
                    return BadRequest(new { field = "DateOfBirth", message = "Bạn phải đủ 18 tuổi." });
            }

            // Kiểm tra trùng Username/Email/Phone
            if (await _db.Accounts.AnyAsync(a => a.Username == model.Username && a.AccountId != id))
                return Conflict(new { field = "Username", message = "Username đã được sử dụng." });
            if (await _db.Accounts.AnyAsync(a => a.Email == model.Email && a.AccountId != id))
                return Conflict(new { field = "Email", message = "Email đã được sử dụng." });
            if (await _db.Accounts.AnyAsync(a => a.Phone == model.Phone && a.AccountId != id))
                return Conflict(new { field = "Phone", message = "SĐT đã được sử dụng." });

            var emailChanged = !string.Equals(user.Email, model.Email, StringComparison.OrdinalIgnoreCase);

            user.Username = model.Username;
            user.FullName = model.FullName;
            user.Email = model.Email;
            user.Phone = model.Phone;
            user.DateOfBirth = model.DateOfBirth;

            if (emailChanged) user.IsEmailConfirmed = false;

            await _db.SaveChangesAsync();

            return Ok(new
            {
                message = emailChanged
                ? "Cập nhật thành công. Vui lòng xác minh lại email mới."
                : "Cập nhật thành công"
            });
        }

        [HttpPost("change-password")]
        [Authorize]
        public async Task<IActionResult> ChangePassword(ChangePasswordRequest model)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);
            if (!PasswordPolicy.IsValid(model.NewPassword))
                return BadRequest(new { message = "Mật khẩu mới không đạt yêu cầu." });

            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (user == null) return NotFound();

            var verify = _hasher.VerifyHashedPassword(user, user.PasswordHash, model.CurrentPassword);
            if (verify == PasswordVerificationResult.Failed)
                return BadRequest(new { message = "Mật khẩu hiện tại không đúng." });

            user.PasswordHash = _hasher.HashPassword(user, model.NewPassword);
            await _db.SaveChangesAsync();

            return Ok(new { message = "Đổi mật khẩu thành công" });
        }

        

        // Gửi email xác minh
        [HttpPost("request-email-verification")]
        [Authorize]
        public async Task<IActionResult> RequestEmailVerification([FromServices] Services.IEmailSender emailSender)
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id);
            if (user == null) return NotFound();

            var token = Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
            var ev = new EmailVerification
            {
                AccountId = user.AccountId,
                Code = token,
                CreatedAt = DateTime.UtcNow,
                IsUsed = false,
                ExpiresAt = DateTime.UtcNow.AddMinutes(15)
            };
            _db.EmailVerifications.Add(ev);
            await _db.SaveChangesAsync();

            await emailSender.SendAsync(user.Email, "Xác minh email AirCloud",
                $"Mã xác minh của bạn là: <b>{token}</b> (hiệu lực 15 phút)");

            return Ok(new { message = "Đã gửi mã xác minh qua email." });
        }

        // Xác minh email
        [HttpPost("verify-email")]
        [Authorize]
        public async Task<IActionResult> VerifyEmail(VerifyEmailRequest req)
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();

            var user = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountId == id && a.Email == req.Email);
            if (user == null) return NotFound(new { message = "Không khớp email." });

            var token = await _db.EmailVerifications
                .Where(x => x.AccountId == id && (x.IsUsed == false))
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync();

            if (token == null || !string.Equals(token.Code, req.Token, StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Mã xác minh không hợp lệ." });

            if (token.ExpiresAt <= DateTime.UtcNow)
                return BadRequest(new { message = "Mã đã hết hạn." });

            token.IsUsed = true;
            user.IsEmailConfirmed = true;
            await _db.SaveChangesAsync();

            return Ok(new { message = "Xác minh email thành công." });
        }

        // 2FA: gửi mã qua email
        [HttpPost("2fa/send")]
        [Authorize]
        public async Task<IActionResult> SendTwoFactorCode([FromServices] Services.IEmailSender emailSender, [FromServices] Services.ISmsSender smsSender)
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();
            var user = await _db.Accounts.FindAsync(id);
            if (user == null) return NotFound();

            var code = new Random().Next(100000, 999999).ToString();
            _db.Otps.Add(new Otp
            {
                AccountId = id,
                Destination = string.IsNullOrWhiteSpace(user.Phone) ? user.Email : user.Phone!,
                Purpose = "2FA",
                Code = code,
                CreatedAt = DateTime.UtcNow,
                IsUsed = false,
                ExpiresAt = DateTime.UtcNow.AddMinutes(5)
            });
            await _db.SaveChangesAsync();

            await emailSender.SendAsync(user.Email, "Mã bảo mật 2 lớp", $"Mã 2FA: <b>{code}</b> (5 phút).");
            if (!string.IsNullOrWhiteSpace(user.Phone))
                await smsSender.SendAsync(user.Phone!, $"AirCloud 2FA code: {code}");

            return Ok(new { message = "Đã gửi mã 2FA qua email và/hoặc SMS." });
        }

        public class TwoFactorEnableRequest { public string Code { get; set; } = default!; }

        [HttpPost("2fa/enable")]
        [Authorize]
        public async Task<IActionResult> EnableTwoFactor(TwoFactorEnableRequest req)
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();

            var otp = await _db.Otps
                .Where(o => o.AccountId == id && o.Purpose == "2FA" && (o.IsUsed == false))
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefaultAsync();

            if (otp == null || otp.ExpiresAt <= DateTime.UtcNow || !string.Equals(otp.Code, req.Code))
                return BadRequest(new { message = "Mã 2FA không hợp lệ/đã hết hạn." });

            otp.IsUsed = true;
            var user = await _db.Accounts.FindAsync(id);
            user!.IsTwoFactorEnabled = true;
            await _db.SaveChangesAsync();
            return Ok(new { message = "Đã bật bảo mật 2 lớp." });
        }

        [HttpPost("2fa/disable")]
        [Authorize]
        public async Task<IActionResult> DisableTwoFactor()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();
            var user = await _db.Accounts.FindAsync(id);
            if (user == null) return NotFound();

            user.IsTwoFactorEnabled = false;
            user.TwoFactorSecret = null;
            await _db.SaveChangesAsync();
            return Ok(new { message = "Đã tắt bảo mật 2 lớp." });
        }

        // Người dùng tự khóa tài khoản
        [HttpPost("lock-self")]
        [Authorize]
        public async Task<IActionResult> LockSelf()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();
            var u = await _db.Accounts.FindAsync(id);
            if (u == null) return NotFound();

            u.IsLocked = true;
            u.LockReason = "User self-locked";
            // Use allowed short tag so it passes DB CHECK and allows self-unlock
            u.LockedBy = "user";
            u.LockedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return Ok(new { message = "Tài khoản đã được tự khóa." });
        }

        // Người dùng tự mở khóa nếu không bị admin khóa
        [HttpPost("unlock-self")]
        [Authorize]
        public async Task<IActionResult> UnlockSelf()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();
            var u = await _db.Accounts.FindAsync(id);
            if (u == null) return NotFound();

            if (u.IsLocked != true)
                return Ok(new { message = "Tài khoản đang mở." });

            var lockedBy = (u.LockedBy ?? string.Empty).Trim().ToLowerInvariant();
            var isAdminLocked = lockedBy == "admin" || lockedBy == "system";
            if (isAdminLocked)
                return StatusCode(403, new { message = "Tài khoản bị admin khóa. Vui lòng liên hệ hỗ trợ." });

            u.IsLocked = false;
            u.LockReason = null;
            u.LockedBy = null;
            u.LockedAt = null;
            await _db.SaveChangesAsync();
            return Ok(new { message = "Đã mở khóa tài khoản." });
        }

        // Xóa hẳn tài khoản (cố gắng delete cứng, fallback ẩn danh)
        [HttpDelete("account/hard")]
        [Authorize]
        public async Task<IActionResult> HardDeleteOwnAccount()
        {
            var idStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idStr, out var id)) return Unauthorized();
            var user = await _db.Accounts.FindAsync(id);
            if (user == null) return NotFound();

            try
            {
                _db.Accounts.Remove(user);
                await _db.SaveChangesAsync();
                return Ok(new { message = "Đã xóa tài khoản vĩnh viễn." });
            }
            catch (DbUpdateException)
            {
                user.IsLocked = true;
                user.LockReason = "User requested deletion (anonymized)";
                user.LockedBy = "system";
                user.LockedAt = DateTime.UtcNow;
                user.Email = $"deleted_{user.AccountId}@example.local";
                user.Phone = null;
                user.FullName = $"Deleted User {user.AccountId}";
                
                user.TwoFactorSecret = null;
                user.IsTwoFactorEnabled = false;
                await _db.SaveChangesAsync();
                return Ok(new { message = "Không thể xóa do ràng buộc dữ liệu. Đã ẩn danh và vô hiệu hóa tài khoản." });
            }
        }
    }
}