using System.Net.Mail;
using DataAnalysis.Application.Abstractions;
using DataAnalysis.Domain;
using Microsoft.EntityFrameworkCore;

namespace DataAnalysis.Application.Services;

public class AuthService(IAppDbContext db, IPasswordHasher hasher, ITokenService tokens)
{
    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        if (!IsValidEmail(email))
            throw new BadRequestException("Invalid email address.");
        if (string.IsNullOrWhiteSpace(request.FullName))
            throw new BadRequestException("Full name is required.");
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length < 8)
            throw new BadRequestException("Password must be at least 8 characters.");

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("Email is already registered.");

        var user = new User
        {
            Email = email,
            FullName = request.FullName.Trim(),
            PasswordHash = hasher.Hash(request.Password),
            Role = UserRole.User
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        return BuildResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = Normalize(request.Email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null || string.IsNullOrEmpty(request.Password) || !hasher.Verify(user.PasswordHash, request.Password))
            throw new UnauthorizedException("Invalid email or password.");
        return BuildResponse(user);
    }

    private AuthResponse BuildResponse(User user)
    {
        var token = tokens.CreateToken(user);
        return new AuthResponse(token.Token, token.ExpiresAt, ToDto(user));
    }

    public static UserDto ToDto(User u) => new(u.Id, u.Email, u.FullName, u.Role.ToString());

    private static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static bool IsValidEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        try { return new MailAddress(email).Address == email; }
        catch (FormatException) { return false; }
    }
}

public class UserService(IAppDbContext db, DatasetAccess access)
{
    public async Task<List<UserDto>> ListAsync(CancellationToken ct)
    {
        var users = await db.Users.AsNoTracking().OrderBy(u => u.CreatedAt).ToListAsync(ct);
        return users.Select(AuthService.ToDto).ToList();
    }

    public async Task<UserDto> ChangeRoleAsync(Guid userId, string role, CancellationToken ct)
    {
        if (!Enum.TryParse<UserRole>(role, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            throw new BadRequestException("Role must be 'User' or 'Admin'.");
        if (access.RequireUserId() == userId)
            throw new BadRequestException("You cannot change your own role.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("User not found.");
        user.Role = parsed;
        await db.SaveChangesAsync(ct);
        return AuthService.ToDto(user);
    }
}
