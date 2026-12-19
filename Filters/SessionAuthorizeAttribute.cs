using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using StajYonetimSistemi.Data;

namespace StajYonetimSistemi.Filters
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public class SessionAuthorizeAttribute : Attribute, IAuthorizationFilter
    {
        private string requiredRole;

        public SessionAuthorizeAttribute(string role = "")
        {
            requiredRole = role;
        }

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            ISession session = context.HttpContext.Session;
            int userId = Convert.ToInt32(session.GetInt32("UserId"));

            // Giriş yapılmamışsa erişimi engelleme
            if (userId == 0)
            {
                RedirectToLogin(context);
                return;
            }

            // Veritabanı bağlantısını alma
            IServiceProvider services = context.HttpContext.RequestServices;
            StajDbContext database = services.GetRequiredService<StajDbContext>();
            var user = database.Users.Find(userId);

            // Hesap bulunamadığında oturumu temizleme
            if (user == null)
            {
                session.Clear();
                RedirectToLogin(context);
                return;
            }

            // Kilitli hesabın oturumunu temizleme
            if (user.IsLocked == true)
            {
                session.Clear();
                RedirectToLogin(context);
                return;
            }

            // Rol değişmişse yeniden giriş isteme
            var role = session.GetString("Role");

            if (role != user.Role)
            {
                session.Clear();
                RedirectToLogin(context);
                return;
            }

            // Farklı role ait işlemlere erişimi engelleme
            if (requiredRole == "")
            {
                return;
            }

            if (user.Role != requiredRole)
            {
                RejectWrongRole(context);
            }
        }

        // Yetkisiz kullanıcıya 403 sayfası döndürüp oradan giriş sayfasına yönlendirme
        private static void RejectWrongRole(AuthorizationFilterContext context)
        {
            string accept = context.HttpContext.Request.Headers.Accept.ToString();

            // JavaScript isteklerine sayfa yerine JSON mesajı döndürme
            if (accept.Contains("application/json"))
            {
                context.Result = new JsonResult(new { message = "Bu işlem için yetkiniz yok." })
                {
                    StatusCode = 403
                };
                return;
            }

            string loginUrl = "/?unauthorized=true";
            context.Result = new ContentResult
            {
                StatusCode = 403,
                ContentType = "text/html; charset=utf-8",
                Content = "<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\">" +
                          $"<meta http-equiv=\"refresh\" content=\"3;url={loginUrl}\">" +
                          "<title>Yetkisiz erişim</title>" +
                          "<link rel=\"stylesheet\" href=\"https://fonts.googleapis.com/css2?family=IBM+Plex+Sans:wght@400;600;700&display=swap\">" +
                          "<link rel=\"stylesheet\" href=\"/css/site.css\"></head>" +
                          "<body><main class=\"panel-card\" style=\"max-width:480px;margin:80px auto;text-align:center\">" +
                          "<h1>403 - Yetkisiz erişim</h1><p>Bu sayfaya erişim yetkiniz yok. " +
                          "3 saniye içinde giriş sayfasına yönlendiriliyorsunuz.</p>" +
                          $"<p><a href=\"{loginUrl}\">Giriş sayfasına git</a></p></main></body></html>"
            };
        }

        private static void RedirectToLogin(AuthorizationFilterContext context)
        {
            context.Result = new RedirectToActionResult(
                "Login",
                "Account",
                routeValues: new { unauthorized = true });
        }
    }
}
