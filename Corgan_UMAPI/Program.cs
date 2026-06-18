using CorganUMAPI;

var builder = WebApplication.CreateBuilder(args);

var adobeOptions = builder.Configuration.GetSection("Adobe").Get<AdobeOptions>()
    ?? throw new InvalidOperationException("Missing 'Adobe' configuration section.");
builder.Services.AddSingleton(adobeOptions);

builder.Services.AddHttpClient<AdobeApi>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

//turn AdobeApiException into a readable JSON error response
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (AdobeApiException ex)
    {
        ctx.Response.StatusCode = ex.StatusCode == 0 ? 502 : ex.StatusCode;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsJsonAsync(new
        {
            error = "Adobe API error",
            statusCode = ex.StatusCode,
            adobeResponse = ex.ResponseBody
        });
    }
    catch (Exception ex)
    {
        ctx.Response.StatusCode = 500;
        ctx.Response.ContentType = "application/json";
        await ctx.Response.WriteAsJsonAsync(new
        {
            error = "Internal server error",
            message = ex.Message,
            type = ex.GetType().Name
        });
    }
});

// 1. Authenticate / connectivity check
app.MapGet("/auth/test", async (AdobeApi api) =>
{
    var token = await api.GetAccessTokenAsync();
    return Results.Ok(new
    {
        authenticated = true,
        tokenPreview = token[..Math.Min(12, token.Length)] + "..."
    });
});

//Retrieve users
app.MapGet("/users", async (AdobeApi api, int page = 0) =>
    Results.Ok(await api.GetUsersAsync(page)));

//Retrieve a specific user via email address
app.MapGet("/users/{email}", async (AdobeApi api, string email) =>
{
    var user = await api.GetUserAsync(email);
    return user is null
        ? Results.NotFound(new { email, found = false })
        : Results.Ok(user);
});

//Check if a user exists
app.MapGet("/users/{email}/exists", async (AdobeApi api, string email) =>
    Results.Ok(new { email, exists = await api.UserExistsAsync(email) }));

//Create a user
app.MapPost("/users", async (AdobeApi api, CreateUserRequest request, bool testOnly = false) =>
    Results.Ok(await api.CreateUserAsync(request, testOnly)));

// 6. Delete a user 
app.MapDelete("/users/{email}", async (AdobeApi api, string email,
    bool deleteAccount = false, bool testOnly = false) =>
    Results.Ok(await api.DeleteUserAsync(email, deleteAccount, testOnly)));

app.Run();