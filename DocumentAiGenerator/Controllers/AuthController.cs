using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using DocumentAiGenerator.Services;
using System.Reflection;

namespace DocumentAiGenerator.Controllers
{
    public class AuthController : Controller
    {
        private readonly UserRepository _userRepository;
        private readonly ILogger<AuthController> _logger;
        private readonly IEncryptionService _encryptionService;

        public AuthController(UserRepository userRepository, ILogger<AuthController> logger, IEncryptionService encryptionService)
        {
            _userRepository = userRepository;
            _logger = logger;
            _encryptionService = encryptionService;
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Chat");
            }

            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                var user = await _userRepository.GetUserByEmailAsync(model.Email);

                if (user == null)
                {
                    ModelState.AddModelError(string.Empty, "البريد الإلكتروني أو كلمة المرور غير صحيحة");
                    return View(model);
                }
                var decryptedPassword = _encryptionService.Decrypt(user.Password);
                if (decryptedPassword != model.Password)
                {
                    ModelState.AddModelError(string.Empty, "البريد الإلكتروني أو كلمة المرور غير صحيحة");
                    return View(model);
                }
                // Continue with normal login flow...
                await SignInUser(user, model.RememberMe);

                // If user must reset password, redirect to reset
                if (user.MustResetPassword)
                {
                    TempData["UserId"] = user.Id;
                    TempData["InfoMessage"] = "يجب تحديث كلمة المرور الخاصة بك للمتابعة";
                    return RedirectToAction("ChangePassword");
                }



                

                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                return RedirectToAction("Index", "Chat");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during login for user {Email}", model.Email);
                ModelState.AddModelError(string.Empty, "حدث خطأ أثناء تسجيل الدخول");
                return View(model);
            }
        }

        [HttpGet]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Chat");
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                // التحقق من عدم وجود البريد الإلكتروني مسبقاً
                if (await _userRepository.EmailExistsAsync(model.Email))
                {
                    ModelState.AddModelError("Email", "البريد الإلكتروني مستخدم مسبقاً");
                    return View(model);
                }

                // تشفير كلمة المرور
                var encryptedPassword = _encryptionService.Encrypt(model.Password);

                // إنشاء المستخدم الجديد
                var user = await _userRepository.CreateUserAsync(
                    model.Email,
                    encryptedPassword,
                    model.ArabicName,
                    model.EnglishName);

                _logger.LogInformation("New user registered: {Email}", user.Email);

                TempData["SuccessMessage"] = "تم إنشاء الحساب بنجاح. يمكنك الآن تسجيل الدخول.";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during registration for user {Email}", model.Email);
                ModelState.AddModelError(string.Empty, "حدث خطأ أثناء إنشاء الحساب");
                return View(model);
            }
        }

       

        [HttpGet]
        [Authorize]
        public IActionResult ChangePassword()
        {
            return View();
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userId))
                {
                    return RedirectToAction("Login");
                }

                var user = await _userRepository.GetUserByIdAsync(userId);
                if (user == null)
                {
                    return RedirectToAction("Login");
                }

                // التحقق من كلمة المرور الحالية
                var currentDecryptedPassword = _encryptionService.Decrypt(user.Password);
                if (currentDecryptedPassword != model.CurrentPassword)
                {
                    ModelState.AddModelError("CurrentPassword", "كلمة المرور الحالية غير صحيحة");
                    return View(model);
                }

                // تشفير كلمة المرور الجديدة
                var newEncryptedPassword = _encryptionService.Encrypt(model.NewPassword);

                // تحديث كلمة المرور في قاعدة البيانات
                await _userRepository.UpdatePasswordAsync(userId, newEncryptedPassword);

                _logger.LogInformation("Password changed for user {Email}", user.Email);

                TempData["SuccessMessage"] = "تم تغيير كلمة المرور بنجاح";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during password change for user {UserId}", User.FindFirst(ClaimTypes.NameIdentifier)?.Value);
                ModelState.AddModelError(string.Empty, "حدث خطأ أثناء تغيير كلمة المرور");
                return View(model);
            }
        }

        


        private async Task SignInUser(User user, bool rememberMe)
        {

         
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Name, $"{user.ArabicName} {user.EnglishName}"),
                new Claim("ArabicName", user.ArabicName),
                new Claim("EnglishName", user.EnglishName)
            };

            var claimsIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var authProperties = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = rememberMe ? DateTimeOffset.UtcNow.AddDays(30) : DateTimeOffset.UtcNow.AddHours(8)
            };

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(claimsIdentity), authProperties);

            await _userRepository.UpdateLastLoginAsync(user.Id);
        }


        [HttpGet]
       // [Authorize]
       // [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            try
            {
                var userEmail = User.FindFirst(ClaimTypes.Email)?.Value;

                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

                _logger.LogInformation("User {Email} logged out successfully", userEmail);

                TempData["SuccessMessage"] = "تم تسجيل الخروج بنجاح";
                return RedirectToAction("Login");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during logout");
                TempData["ErrorMessage"] = "حدث خطأ أثناء تسجيل الخروج";
                return RedirectToAction("Login");
            }
        }

        //[HttpPost]
        //[Authorize]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> Logout()
        //{
        //    await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        //    _logger.LogInformation("User logged out");
        //    return RedirectToAction("Login");
        //}

    }
}