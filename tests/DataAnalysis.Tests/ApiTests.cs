using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DataAnalysis.Application;

namespace DataAnalysis.Tests;

public class AuthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Register_then_login_returns_token()
    {
        var client = factory.CreateClient();
        var email = TestHelpers.NewEmail();

        var registered = await TestHelpers.RegisterAsync(client, email);
        Assert.False(string.IsNullOrEmpty(registered.Token));
        Assert.Equal("User", registered.User.Role);

        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, TestHelpers.Password));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Register_duplicate_email_conflicts()
    {
        var client = factory.CreateClient();
        var email = TestHelpers.NewEmail();
        await TestHelpers.RegisterAsync(client, email);

        var again = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, "Dup", TestHelpers.Password));
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Register_rejects_short_password()
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(TestHelpers.NewEmail(), "Test", "short"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_wrong_password_is_unauthorized()
    {
        var client = factory.CreateClient();
        var email = TestHelpers.NewEmail();
        await TestHelpers.RegisterAsync(client, email);

        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "wrong-password"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Protected_endpoint_requires_token()
    {
        var response = await factory.CreateClient().GetAsync("/api/datasets");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Users_endpoint_is_admin_only_and_role_can_be_changed()
    {
        var userClient = factory.CreateClient();
        var user = await TestHelpers.RegisterAsync(userClient);
        TestHelpers.Authorize(userClient, user.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await userClient.GetAsync("/api/users")).StatusCode);

        var admin = await TestHelpers.AdminClientAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users")).StatusCode);

        var change = await admin.PutAsJsonAsync($"/api/users/{user.User.Id}/role", new ChangeRoleRequest("Admin"));
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        var updated = await change.Content.ReadFromJsonAsync<UserDto>();
        Assert.Equal("Admin", updated!.Role);

        var invalid = await admin.PutAsJsonAsync($"/api/users/{user.User.Id}/role", new ChangeRoleRequest("Root"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}

public class DatasetTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Upload_csv_then_list_get_and_delete()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);

        var dataset = await TestHelpers.UploadCsvAsync(client);
        Assert.Equal("sample.csv", dataset.FileName);
        Assert.Equal("Csv", dataset.FileType);

        var list = await client.GetFromJsonAsync<List<DatasetDto>>("/api/datasets");
        Assert.Contains(list!, d => d.Id == dataset.Id);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/datasets/{dataset.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/datasets/{dataset.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/datasets/{dataset.Id}")).StatusCode);
    }

    [Fact]
    public async Task Upload_rejects_unsupported_extension()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);
        var response = await client.PostAsync("/api/datasets",
            TestHelpers.FileForm("notes.txt", TestHelpers.SampleCsv()));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Upload_rejects_header_only_csv()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);
        var response = await client.PostAsync("/api/datasets",
            TestHelpers.FileForm("empty.csv", System.Text.Encoding.UTF8.GetBytes("a,b,c\n")));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Upload_rejects_fake_xlsx()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);
        var response = await client.PostAsync("/api/datasets",
            TestHelpers.FileForm("fake.xlsx", TestHelpers.SampleCsv()));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Other_users_cannot_see_or_delete_a_dataset()
    {
        var owner = await TestHelpers.AuthenticatedClientAsync(factory);
        var dataset = await TestHelpers.UploadCsvAsync(owner);

        var stranger = await TestHelpers.AuthenticatedClientAsync(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/datasets/{dataset.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/datasets/{dataset.Id}")).StatusCode);

        var strangerList = await stranger.GetFromJsonAsync<List<DatasetDto>>("/api/datasets");
        Assert.DoesNotContain(strangerList!, d => d.Id == dataset.Id);
    }
}

public class AnalysisTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Full_flow_upload_analyze_and_read_dashboard()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);
        var dataset = await TestHelpers.UploadCsvAsync(client);

        var start = await client.PostAsync($"/api/datasets/{dataset.Id}/analyses", null);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);
        var job = (await start.Content.ReadFromJsonAsync<AnalysisJobDto>())!;

        var finished = await TestHelpers.WaitForJobAsync(client, job.Id);
        Assert.Equal("Completed", finished.Status);

        var overview = await client.GetFromJsonAsync<JsonElement>($"/api/datasets/{dataset.Id}/dashboard/overview");
        Assert.Equal(3, overview.GetProperty("totalRecords").GetInt32());
        Assert.Equal(1, overview.GetProperty("missingValues").GetInt32());

        foreach (var section in new[] { "summary", "correlation", "distribution", "charts" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/datasets/{dataset.Id}/dashboard/{section}")).StatusCode);

        var full = (await client.GetFromJsonAsync<DashboardDto>($"/api/datasets/{dataset.Id}/dashboard"))!;
        Assert.Equal(job.Id, full.JobId);
        Assert.Equal(5, full.Sections.Count);
        Assert.True(full.Sections.ContainsKey("statisticalSummary"));

        var history = await client.GetFromJsonAsync<List<AnalysisJobDto>>($"/api/datasets/{dataset.Id}/analyses");
        Assert.Single(history!);
    }

    [Fact]
    public async Task Dashboard_before_any_analysis_is_not_found()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);
        var dataset = await TestHelpers.UploadCsvAsync(client);

        var response = await client.GetAsync($"/api/datasets/{dataset.Id}/dashboard/overview");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Failed_analysis_is_recorded_with_error()
    {
        var client = await TestHelpers.AuthenticatedClientAsync(factory);
        var dataset = await TestHelpers.UploadCsvAsync(client);

        factory.Analysis.Fail = true;
        try
        {
            var start = await client.PostAsync($"/api/datasets/{dataset.Id}/analyses", null);
            var job = (await start.Content.ReadFromJsonAsync<AnalysisJobDto>())!;

            var finished = await TestHelpers.WaitForJobAsync(client, job.Id);
            Assert.Equal("Failed", finished.Status);
            Assert.Contains("exploded", finished.Error);
        }
        finally
        {
            factory.Analysis.Fail = false;
        }
    }

    [Fact]
    public async Task Other_users_cannot_start_analysis_or_read_jobs()
    {
        var owner = await TestHelpers.AuthenticatedClientAsync(factory);
        var dataset = await TestHelpers.UploadCsvAsync(owner);
        var start = await owner.PostAsync($"/api/datasets/{dataset.Id}/analyses", null);
        var job = (await start.Content.ReadFromJsonAsync<AnalysisJobDto>())!;
        await TestHelpers.WaitForJobAsync(owner, job.Id);

        var stranger = await TestHelpers.AuthenticatedClientAsync(factory);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/datasets/{dataset.Id}/analyses", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/analyses/{job.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/datasets/{dataset.Id}/dashboard")).StatusCode);
    }
}
