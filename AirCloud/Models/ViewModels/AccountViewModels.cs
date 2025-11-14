using AirCloud.Models;
using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace AirCloud.Models.ViewModels
{
    public static class PasswordPolicy
    {
        public static bool IsValid(string? password)
        {
            if (string.IsNullOrWhiteSpace(password)) return false;
            if (password.Length < 8 || password.Length > 30) return false;
            var hasUpper = Regex.IsMatch(password, "[A-Z]");
            var hasLower = Regex.IsMatch(password, "[a-z]");
            var hasDigit = Regex.IsMatch(password, "\\d");
            var hasSpecial = Regex.IsMatch(password, "[^a-zA-Z0-9]");
            return hasUpper && hasLower && hasDigit && hasSpecial;
        }
    }

    public class RegisterRequest
    {
        [Required, StringLength(50, MinimumLength = 3)]
        public string Username { get; set; } = default!;

        [Required, EmailAddress, StringLength(150)]
        public string Email { get; set; } = default!;

        [Required, StringLength(150, MinimumLength = 2)]
        public string FullName { get; set; } = default!;

        [Required]
        public string Password { get; set; } = default!;

        [Required, Compare(nameof(Password))]
        public string ConfirmPassword { get; set; } = default!;

        [Required, RegularExpression("^\\d{10}$", ErrorMessage = "Số điện thoại phải gồm đúng 10 chữ số.")]
        public string Phone { get; set; } = default!;

        [Required]
        [DataType(DataType.Date)]
        public DateTime DateOfBirth { get; set; }

        [Required]
        public bool AcceptTerms { get; set; }

        [Required]
        public bool AcceptPrivacy { get; set; }
    }

    public class LoginRequest
    {
        [Required]
        public string UsernameOrEmail { get; set; } = default!;

        [Required]
        public string Password { get; set; } = default!;

        public bool RememberMe { get; set; }
    }

    public class ForgotPasswordRequest
    {
        [Required, EmailAddress]
        public string Email { get; set; } = default!;
    }

    public class ResetPasswordRequest
    {
        [Required]
        public string Token { get; set; } = default!;

        [Required]
        public string Email { get; set; } = default!;

        [Required]
        public string Password { get; set; } = default!;

        [Required, Compare(nameof(Password))]
        public string ConfirmPassword { get; set; } = default!;
    }

    public class TwoFactorSetupRequest
    {
        [Required]
        public string Code { get; set; } = default!;
    }

    public class ProfileResponse
    {
        public int AccountId { get; set; }
        public string Username { get; set; } = default!;
        public string Email { get; set; } = default!;
        public string FullName { get; set; } = default!;
        public string? Phone { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string Role { get; set; } = default!;
        public int? LoyaltyPoints { get; set; }
        public string? MembershipTier { get; set; }
        public DateTime? CreatedAt { get; set; }
        public bool IsEmailConfirmed { get; set; }
        public bool IsTwoFactorEnabled { get; set; }
        public DateTime? LastLoginAt { get; set; }
        public bool IsLocked { get; set; }
        public string? LockReason { get; set; }
    }

    public class UpdateProfileRequest
    {
        [Required(ErrorMessage = "Vui lòng nhập Username."), StringLength(50, MinimumLength = 3, ErrorMessage = "Username phải từ 3-50 ký tự.")]
        public string Username { get; set; } = default!;

        [Required(ErrorMessage = "Vui lòng nhập họ và tên."), StringLength(150, MinimumLength = 2, ErrorMessage = "Họ và tên phải từ 2-150 ký tự."), RegularExpression("^[\\p{Lu}].*$", ErrorMessage = "Họ và tên phải bắt đầu bằng chữ hoa.")]
        public string FullName { get; set; } = default!;

        [Required(ErrorMessage = "Vui lòng nhập email."), EmailAddress(ErrorMessage = "Email không hợp lệ."), StringLength(150, ErrorMessage = "Email tối đa 150 ký tự.")]
        public string Email { get; set; } = default!;

        [Required(ErrorMessage = "Vui lòng nhập số điện thoại."), RegularExpression("^\\d{10}$", ErrorMessage = "Số điện thoại phải gồm đúng 10 chữ số.")]
        public string Phone { get; set; } = default!;

        [DataType(DataType.Date)]
        public DateOnly? DateOfBirth { get; set; }
    
    }

    public class ChangePasswordRequest
    {
        [Required]
        public string CurrentPassword { get; set; } = default!;

        [Required]
        public string NewPassword { get; set; } = default!;

        [Required, Compare(nameof(NewPassword))]
        public string ConfirmNewPassword { get; set; } = default!;
    }

    public class EmailVerificationRequest
    {
        [Required, EmailAddress]
        public string Email { get; set; } = default!;
    }

    public class VerifyEmailRequest
    {
        [Required]
        public string Token { get; set; } = default!;

        [Required, EmailAddress]
        public string Email { get; set; } = default!;
    }

    public class SocialLoginRequest
    {
        [Required]
        public string Provider { get; set; } = default!; // "Facebook" or "Google"

        [Required]
        public string AccessToken { get; set; } = default!;
    }

    // Admin ViewModels
    public class AdminDashboardViewModel
    {
        public int TotalUsers { get; set; }
        public int TotalBookings { get; set; }
        public decimal TotalRevenue { get; set; }
        public int ActiveUsers { get; set; }
        public List<RecentBookingViewModel> RecentBookings { get; set; } = new();
        public List<UserActivityViewModel> UserActivities { get; set; } = new();
    }

    public class RecentBookingViewModel
    {
        public int BookingId { get; set; }
        public string BookingCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
    public class UserActivityViewModel
    {
        public string Username { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public string IpAddress { get; set; } = string.Empty;
    }

    public class UserManagementViewModel
    {
        public List<Account> Users { get; set; } = new();
        public int TotalUsers { get; set; }
        public int PageNumber { get; set; }
        public int PageSize { get; set; } = 10;
        public string? SearchTerm { get; set; }
        public string? RoleFilter { get; set; }
        public string? StatusFilter { get; set; }
    }

    public class LockAccountRequest
    {
        [Required]
        public int AccountId { get; set; }

        [Required]
        public string Reason { get; set; } = default!;
    }

    public class UnlockAccountRequest
    {
        [Required]
        public int AccountId { get; set; }
    }
    public class CreateUserRequest
{
    [Required, StringLength(50, MinimumLength = 3)]
    public string Username { get; set; } = default!;

    [Required, EmailAddress, StringLength(150)]
    public string Email { get; set; } = default!;

    [Required, StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = default!;

    [RegularExpression("^\\d{10}$", ErrorMessage = "Số điện thoại phải gồm đúng 10 chữ số.")]
    public string? Phone { get; set; }

    [DataType(DataType.Date)]
    public DateTime? DateOfBirth { get; set; }

    [Required]
    public int RoleId { get; set; }
}
    public class TwoFactorLoginRequest
    {
        [Required] public string UsernameOrEmail { get; set; } = default!;
        [Required] public string Code { get; set; } = default!;
        public string Channel { get; set; } = "email"; // "email" | "phone"
    }
}