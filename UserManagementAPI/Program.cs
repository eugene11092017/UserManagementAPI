using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Swashbuckle.AspNetCore.SwaggerGen;

var builder = WebApplication.CreateBuilder(args);

// Add services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Configure middleware pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Custom middleware pipeline
app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<AuthenticationMiddleware>();
app.UseMiddleware<LoggingMiddleware>();

app.UseAuthorization();
app.MapControllers();

app.Run();

// Enhanced User model with validation
public class User
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Name is required")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 100 characters")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Email is required")]
    [EmailAddress(ErrorMessage = "Invalid email format")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Department is required")]
    [StringLength(50, ErrorMessage = "Department cannot exceed 50 characters")]
    public string? Department { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}

// Fixed and optimized controller
[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private static readonly Dictionary<int, User> _users = new();
    private static int _nextId = 1;
    private static readonly object _lock = new();
    private readonly ILogger<UsersController> _logger;

    public UsersController(ILogger<UsersController> logger)
    {
        _logger = logger;
    }

    [HttpPost]
    public IActionResult CreateUser(User user)
    {
        try
        {
            // Additional custom validation
            if (!IsValidEmail(user.Email))
            {
                return BadRequest(new { error = "Invalid email format" });
            }

            lock (_lock)
            {
                user.Id = _nextId++;
                user.CreatedAt = DateTime.UtcNow;
                _users[user.Id] = user;
                
                _logger.LogInformation($"User created: {user.Id} - {user.Name}");
                return CreatedAtAction(nameof(GetUser), new { id = user.Id }, user);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating user");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    [HttpGet("{id}")]
    public IActionResult GetUser(int id)
    {
        try
        {
            if (!_users.TryGetValue(id, out var user))
            {
                return NotFound(new { error = $"User with ID {id} not found" });
            }

            return Ok(user);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error retrieving user {id}");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    [HttpGet]
    public IActionResult GetAllUsers([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        try
        {
            // Performance optimization: Implement pagination
            var totalUsers = _users.Count;
            var totalPages = (int)Math.Ceiling(totalUsers / (double)pageSize);
            
            if (page < 1) page = 1;
            if (page > totalPages && totalPages > 0) page = totalPages;

            var users = _users.Values
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            var result = new
            {
                TotalCount = totalUsers,
                Page = page,
                PageSize = pageSize,
                TotalPages = totalPages,
                Users = users
            };

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving all users");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    [HttpPut("{id}")]
    public IActionResult UpdateUser(int id, User updatedUser)
    {
        try
        {
            if (!_users.ContainsKey(id))
            {
                return NotFound(new { error = $"User with ID {id} not found" });
            }

            // Validation
            if (!IsValidEmail(updatedUser.Email))
            {
                return BadRequest(new { error = "Invalid email format" });
            }

            lock (_lock)
            {
                var existingUser = _users[id];
                existingUser.Name = updatedUser.Name;
                existingUser.Email = updatedUser.Email;
                existingUser.Department = updatedUser.Department;
                existingUser.UpdatedAt = DateTime.UtcNow;

                _logger.LogInformation($"User updated: {id}");
                return Ok(existingUser);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error updating user {id}");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    [HttpDelete("{id}")]
    public IActionResult DeleteUser(int id)
    {
        try
        {
            if (!_users.ContainsKey(id))
            {
                return NotFound(new { error = $"User with ID {id} not found" });
            }

            lock (_lock)
            {
                _users.Remove(id);
                _logger.LogInformation($"User deleted: {id}");
                return NoContent();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error deleting user {id}");
            return StatusCode(500, new { error = "Internal server error" });
        }
    }

    private bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        try
        {
            // Enhanced email validation
            var emailRegex = new Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$");
            return emailRegex.IsMatch(email);
        }
        catch
        {
            return false;
        }
    }
}

// Middleware 1: Error Handling Middleware
public class ErrorHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorHandlingMiddleware> _logger;

    public ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception occurred");
            
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            
            var errorResponse = new
            {
                error = "An unexpected error occurred",
                message = context.RequestServices.GetService<IWebHostEnvironment>()?.IsDevelopment() == true ? ex.Message : null,
                timestamp = DateTime.UtcNow
            };
            
            await context.Response.WriteAsJsonAsync(errorResponse);
        }
    }
}

// Middleware 2: Authentication Middleware
public class AuthenticationMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<AuthenticationMiddleware> _logger;
    private const string AuthHeader = "Authorization";
    private const string BearerPrefix = "Bearer ";
    private readonly HashSet<string> _validTokens = new()
    {
        "admin-token-12345",
        "hr-token-67890",
        "it-token-54321"
    };

    public AuthenticationMiddleware(RequestDelegate next, ILogger<AuthenticationMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Skip authentication for Swagger UI and health checks
        var path = context.Request.Path.Value;
        if (path?.Contains("/swagger") == true || path == "/" || path == "/favicon.ico")
        {
            await _next(context);
            return;
        }

        // Check for Authorization header
        if (!context.Request.Headers.TryGetValue(AuthHeader, out var authHeader))
        {
            _logger.LogWarning($"Unauthorized access attempt to {context.Request.Path}");
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { error = "Authorization header is required" });
            return;
        }

        var token = authHeader.ToString();
        if (!token.StartsWith(BearerPrefix))
        {
            _logger.LogWarning($"Invalid token format for {context.Request.Path}");
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { error = "Token must use Bearer format" });
            return;
        }

        var actualToken = token[BearerPrefix.Length..];
        if (!_validTokens.Contains(actualToken))
        {
            _logger.LogWarning($"Invalid token used for {context.Request.Path}");
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new { error = "Invalid or expired token" });
            return;
        }

        // Add user claims to context for authorization if needed
        context.Items["UserToken"] = actualToken;
        context.Items["IsAuthenticated"] = true;

        _logger.LogInformation($"Authenticated request to {context.Request.Path}");
        await _next(context);
    }
}

// Middleware 3: Logging Middleware
public class LoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<LoggingMiddleware> _logger;

    public LoggingMiddleware(RequestDelegate next, ILogger<LoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        
        // Log request
        var requestLog = new
        {
            Method = context.Request.Method,
            Path = context.Request.Path,
            QueryString = context.Request.QueryString.ToString(),
            ClientIP = context.Connection.RemoteIpAddress?.ToString(),
            UserAgent = context.Request.Headers.UserAgent.ToString(),
            Timestamp = DateTime.UtcNow
        };
        
        _logger.LogInformation($"Request: {System.Text.Json.JsonSerializer.Serialize(requestLog)}");

        // Store original response body stream
        var originalBodyStream = context.Response.Body;
        using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        try
        {
            await _next(context);
            stopwatch.Stop();

            // Log response
            var responseLog = new
            {
                StatusCode = context.Response.StatusCode,
                ContentType = context.Response.ContentType,
                Duration = stopwatch.ElapsedMilliseconds,
                Timestamp = DateTime.UtcNow
            };

            var logLevel = context.Response.StatusCode >= 400 ? LogLevel.Error : LogLevel.Information;
            _logger.Log(logLevel, $"Response: {System.Text.Json.JsonSerializer.Serialize(responseLog)}");

            // Copy response back to original stream
            responseBody.Seek(0, SeekOrigin.Begin);
            await responseBody.CopyToAsync(originalBodyStream);
        }
        finally
        {
            context.Response.Body = originalBodyStream;
        }
    }
}