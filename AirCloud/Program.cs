using AirCloud.Data;

using AirCloud.Models;
using AirCloud.Services;
using AirCloud.Hubs;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using IEmailSender = AirCloud.Services.IEmailSender;
using AirCloud.Pages.Services;

var builder = WebApplication.CreateBuilder(args);

// Database Configuration
var connectionString = builder.Configuration.GetConnectionString("AirCloudConnection")
                       ?? throw new InvalidOperationException("Connection string 'AirCloudConnection' not found.");

builder.Services.AddDbContext<AirCloudContext>(options =>
    options.UseSqlServer(connectionString));

// Authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
    });

// Authorization
builder.Services.AddAuthorization();

// Services
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddTransient<IEmailSender, EmailSender>();
builder.Services.AddTransient<ISmsSender, SmsSender>();
builder.Services.AddSingleton<INotificationService, InMemoryNotificationService>();
builder.Services.AddSingleton<IActivityService, InMemoryActivityService>();
builder.Services.AddTransient<IBannerService, BannerService>();
builder.Services.AddTransient<IPromotionService, PromotionService>();
builder.Services.AddTransient<ISupportService, SupportService>();

// Controllers and Views
builder.Services.AddControllersWithViews()
    .AddViewOptions(options => options.HtmlHelperOptions.ClientValidationEnabled = true);
builder.Services.AddHttpContextAccessor();

// Realtime
builder.Services.AddSignalR();

// Razor Pages: cho phép ẩn danh vào trang Home (/Index)
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AllowAnonymousToPage("/Index");
});

var app = builder.Build();

// Pipeline Configuration
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// Điều hướng "/" về Razor Page Home (/Index) để luôn ra Home trước
app.MapGet("/", () => Results.Redirect("/Index"));

// Routing MVC và Razor Pages
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();

// SignalR hubs
app.MapHub<SupportHub>("/hubs/support");

// Seed dữ liệu
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AirCloudContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();

    if (!await db.Roles.AnyAsync())
    {
        db.Roles.AddRange(
            new Role { RoleId = 1, RoleName = "User" },
            new Role { RoleId = 2, RoleName = "Admin" }
        );
        await db.SaveChangesAsync();
    }

    var admin = await db.Accounts.FirstOrDefaultAsync(a => a.Username == "admin");
    if (admin == null)
    {
        admin = new Account
        {
            Username = "admin",
            FullName = "Administrator",
            Email = "ntp25112005@gmail.com",
            RoleId = 2,
            CreatedAt = DateTime.UtcNow,
            IsEmailConfirmed = true
        };
        admin.PasswordHash = hasher.HashPassword(admin, "Fat123@");
        db.Accounts.Add(admin);
        await db.SaveChangesAsync();
    }

    // Seed CustomerSupportAuto Q&A nếu trống
    if (!await db.CustomerSupportAutos.AnyAsync())
    {
        var now = DateTime.UtcNow;
        db.CustomerSupportAutos.AddRange(
            new CustomerSupportAuto { Keyword = "đổi vé", ResponseText = "Bạn có thể đổi vé trước giờ bay tối thiểu 24 giờ. Phí đổi áp dụng theo hạng vé. Vào Trang cá nhân > Đơn đặt > Chọn chuyến > Đổi vé.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "hoàn vé", ResponseText = "Hoàn vé được hỗ trợ với một số hạng vé. Gửi yêu cầu hoàn trong Đơn đặt hoặc liên hệ hỗ trợ. Phí/điều kiện theo quy định hãng.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "hành lý", ResponseText = "Mỗi hành khách được 1 kiện xách tay ~7kg (tùy hãng). Hành lý ký gửi mua thêm ở bước thanh toán hoặc trong mục Đơn đặt.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "check in", ResponseText = "Check-in online thường mở trước giờ bay 24-48h. Bạn có thể check-in tại website hãng hoặc quầy sân bay.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "đổi tên", ResponseText = "Sửa tên phụ thuộc quy định hãng. Vui lòng cung cấp mã đặt chỗ và CMND/Hộ chiếu để được hỗ trợ.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "thanh toán", ResponseText = "AirCloud hỗ trợ thẻ nội địa/quốc tế, ví điện tử. Nếu thanh toán thất bại, vui lòng thử lại hoặc chọn phương thức khác.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "mã đặt", ResponseText = "Mã đặt chỗ (PNR) được gửi qua email sau khi thanh toán thành công và hiển thị tại Trang cá nhân > Đơn đặt.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "đổi chuyến", ResponseText = "Bạn có thể đổi ngày/giờ bay nếu hạng vé cho phép. Vào Đơn đặt > Chi tiết > Đổi chuyến để xem chi phí và thao tác.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "visa", ResponseText = "AirCloud không cấp visa nhưng có thể cung cấp xác nhận đặt vé để hỗ trợ hồ sơ. Vui lòng liên hệ nếu cần.", CreatedAt = now },
            new CustomerSupportAuto { Keyword = "giá vé", ResponseText = "Giá vé biến động theo thời điểm và chỗ trống. Hãy tìm kiếm lại hoặc bật thông báo khuyến mãi để săn giá tốt.", CreatedAt = now }
        );
        await db.SaveChangesAsync();
    }
}

app.Run();