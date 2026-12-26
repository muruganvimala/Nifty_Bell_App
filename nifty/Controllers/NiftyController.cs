
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

[ApiController]
[Route("api/[controller]")]
public class NiftyController : ControllerBase
{
    private readonly NseMcpClient _nse;

    public NiftyController(NseMcpClient nse)
    {
        _nse = nse;
    }


    [HttpGet("history")]
    public async Task<IActionResult> GetHistory(
        CancellationToken cancellationToken)
    {
        await _nse.InitializeAsync(cancellationToken);

        // First 12 months
        using var latestResponse =
            await _nse.GetIndexHistoryAsync(
                "Nifty 50",
                12,
                "2026-12-24",
                cancellationToken);

        var latest = ExtractIndexData(latestResponse);

        // Read the pagination date returned by NSE
        var previousEndDate =
            latest.RootElement.GetProperty("next_end_date")
                .GetString();

        if (string.IsNullOrWhiteSpace(previousEndDate))
            return BadRequest("NSE did not return next_end_date.");

        // Previous 12 months
        using var previousResponse =
            await _nse.GetIndexHistoryAsync(
                "Nifty 50",
                12,
                previousEndDate,
                cancellationToken);

        var previous = ExtractIndexData(previousResponse);

        var latestData = latest.RootElement
            .GetProperty("data")
            .EnumerateArray()
            .Select(x => x.Clone());

        var previousData = previous.RootElement
            .GetProperty("data")
            .EnumerateArray()
            .Select(x => x.Clone());

        var combined = previousData
            .Concat(latestData)
            .GroupBy(x => x.GetProperty("date").GetString())
            .Select(g => g.First())
            .OrderBy(x => x.GetProperty("date").GetString())
            .ToList();

        return Ok(new
        {
            Index = "Nifty 50",
            FromDate = combined.First().GetProperty("date").GetString(),
            ToDate = combined.Last().GetProperty("date").GetString(),
            TradingDays = combined.Count,
            Data = combined
        });
    }

    // Extract the actual NSE tool response from MCP envelope
    private static JsonDocument ExtractIndexData(
        JsonDocument response)
    {
        var text = response.RootElement
            .GetProperty("result")
            .GetProperty("content")
            .EnumerateArray()
            .First(x => x.GetProperty("type").GetString() == "text")
            .GetProperty("text")
            .GetString();

        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException(
                "NSE returned empty index data.");

        return JsonDocument.Parse(text);
    }


    [HttpGet("tools")]
    public async Task<IActionResult> GetTools(
        CancellationToken cancellationToken)
    {
        await _nse.InitializeAsync(cancellationToken);

        using var result = await _nse.ListToolsAsync(
            cancellationToken);

        return Content(
            result.RootElement.GetRawText(),
            "application/json");
    }
}
