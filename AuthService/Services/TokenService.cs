using AuthService.Data;
using AuthService.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace AuthService.Services
{
    public class TokenService
    {
        private readonly IConfiguration _config;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly AuthDbContext _dbContext;

        public TokenService(IConfiguration config, UserManager<IdentityUser> userManager, AuthDbContext dbContext)
        {
            _config = config;
            _userManager = userManager;
            _dbContext = dbContext;
        }

        public async Task<(string AccessToken, string RefreshToken)> GenerateTokensAsync(IdentityUser user, string deviceId)
        {
            // Generate JWT access token
            var claims = new List<Claim>
    {
        new Claim(JwtRegisteredClaimNames.Sub, user.Id),
        new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        new Claim(ClaimTypes.Name, user.UserName),
        new Claim("scope", "order.read") // Add scope claim for OrderService
    };
            var roles = await _userManager.GetRolesAsync(user);
            claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(int.Parse(_config["Jwt:AccessTokenLifetimeMinutes"])),
                signingCredentials: creds
            );
            var accessToken = new JwtSecurityTokenHandler().WriteToken(token);

            // Generate and store refresh token
            var refreshToken = GenerateRefreshToken();
            var refreshTokenHash = HashRefreshToken(refreshToken);
            var refreshTokenEntity = new RefreshToken
            {
                UserId = user.Id,
                TokenHash = refreshTokenHash,
                DeviceId = deviceId,
                IssuedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddDays(int.Parse(_config["Jwt:RefreshTokenLifetimeDays"])),
                IsRevoked = false
            };
            _dbContext.RefreshTokens.Add(refreshTokenEntity);
            await _dbContext.SaveChangesAsync();

            return (accessToken, refreshToken);
        }
        public async Task<(string AccessToken, string NewRefreshToken)?> RefreshTokenAsync(string refreshToken, string deviceId)
        {
            var tokenHash = HashRefreshToken(refreshToken);
            var storedToken = _dbContext.RefreshTokens
                .FirstOrDefault(rt => rt.TokenHash == tokenHash && rt.DeviceId == deviceId && !rt.IsRevoked && rt.ExpiresAt > DateTime.UtcNow);

            if (storedToken == null)
                return null;

            var user = await _userManager.FindByIdAsync(storedToken.UserId);
            if (user == null)
                return null;

            // Revoke old refresh token
            storedToken.IsRevoked = true;
            _dbContext.RefreshTokens.Update(storedToken);
            await _dbContext.SaveChangesAsync();

            // Generate new tokens
            return await GenerateTokensAsync(user, deviceId);
        }

        public async Task<bool> RevokeRefreshTokenAsync(string refreshToken, string deviceId)
        {
            var tokenHash = HashRefreshToken(refreshToken);
            var storedToken = _dbContext.RefreshTokens
                .FirstOrDefault(rt => rt.TokenHash == tokenHash && rt.DeviceId == deviceId && !rt.IsRevoked);

            if (storedToken == null)
                return false;

            storedToken.IsRevoked = true;
            _dbContext.RefreshTokens.Update(storedToken);
            await _dbContext.SaveChangesAsync();
            return true;
        }

        private string GenerateRefreshToken()
        {
            var randomNumber = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomNumber);
            return Convert.ToBase64String(randomNumber);
        }

        private string HashRefreshToken(string token)
        {
            using var sha256 = SHA256.Create();
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(token));
            return Convert.ToBase64String(bytes);
        }
    }
}