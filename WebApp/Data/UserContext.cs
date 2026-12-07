using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WebApp.Models;

namespace WebApp.Data
{
    public class UserContext : IdentityDbContext<Users>
    {
        public UserContext(DbContextOptions options) : base(options)
        {
        }
    }
}