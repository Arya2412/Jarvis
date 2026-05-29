using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Jarvis.Core.Models;
using Jarvis.Core.Services;
using Jarvis.Core.Session;

namespace Jarvis.Core.Tools.Transport;

/// <summary>
/// Searches RedBus for available buses between two cities on a given date.
/// Uses Playwright to load the JS-rendered page and scrapes bus listings.
/// </summary>
public class RedBusTool : IToolHandler
{
    private readonly PlaywrightService _playwright;
    private readonly SessionState _session;

    public string Name => "search_buses";
    public string Description =>
        "Searches for available buses between two Indian cities on a specific date using RedBus. " +
        "Returns list of buses with operator name, departure/arrival time, duration, price, seats and rating. " +
        "Use this when user asks about bus travel, bus tickets, or bus availability between cities.";

    // City name → (cityId, urlSlug)
    // Add more cities here as needed
    private static readonly Dictionary<string, (string Id, string Slug)> CityMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["pune"]        = ("130",  "pune"),
            ["mumbai"]      = ("462",  "mumbai"),
            ["delhi"]       = ("122",  "delhi"),
            ["bangalore"]   = ("212",  "bangalore"),
            ["bengaluru"]   = ("212",  "bangalore"),
            ["hyderabad"]   = ("137",  "hyderabad"),
            ["chennai"]     = ("111",  "chennai"),
            ["kolkata"]     = ("155",  "kolkata"),
            ["ahmedabad"]   = ("184",  "ahmedabad"),
            ["nagpur"]      = ("167",  "nagpur"),
            ["nashik"]      = ("169",  "nashik"),
            ["aurangabad"]  = ("198",  "aurangabad"),
            ["goa"]         = ("132",  "goa"),
            ["surat"]       = ("191",  "surat"),
            ["jaipur"]      = ("140",  "jaipur"),
            ["indore"]      = ("138",  "indore"),
            ["bhopal"]      = ("206",  "bhopal"),
            ["lucknow"]     = ("160",  "lucknow"),
            ["coimbatore"]  = ("113",  "coimbatore"),
        };

    public RedBusTool(PlaywrightService playwright, SessionState session)
    {
        _playwright = playwright;
        _session = session;
    }

    public object GetParameterSchema() => new
    {
        type = "object",
        properties = new
        {
            from = new
            {
                type = "string",
                description = "Origin city name e.g. 'Pune', 'Mumbai', 'Delhi'"
            },
            to = new
            {
                type = "string",
                description = "Destination city name e.g. 'Mumbai', 'Bangalore', 'Goa'"
            },
            date = new
            {
                type = "string",
                description = "Travel date in DD-MMM-YYYY format e.g. '27-May-2026'"
            }
        },
        required = new[] { "from", "to", "date" }
    };

    public async Task<string> ExecuteAsync(JsonElement args)
    {
        var from = args.GetProperty("from").GetString()?.Trim() ?? "";
        var to   = args.GetProperty("to").GetString()?.Trim() ?? "";
        var date = args.GetProperty("date").GetString()?.Trim() ?? "";

        Console.WriteLine($"  [RedBus] Searching buses: {from} → {to} on {date}");

        // If a previous booking session is still open, destroy it
        // User is starting a fresh search — old page is no longer relevant
        if (_session.IsActive())
        {
            Console.WriteLine("  [RedBus] Destroying previous active session before new search.");
            await _session.DestroyAsync("new search started");
        }

        // Validate cities
        if (!CityMap.TryGetValue(from, out var fromCity))
            return $"Sorry, '{from}' is not in the supported city list. " +
                   $"Supported cities: {string.Join(", ", CityMap.Keys)}.";

        if (!CityMap.TryGetValue(to, out var toCity))
            return $"Sorry, '{to}' is not in the supported city list. " +
                   $"Supported cities: {string.Join(", ", CityMap.Keys)}.";

        // Build RedBus URL
        var url = $"https://www.redbus.in/bus-tickets/{fromCity.Slug}-to-{toCity.Slug}" +
                  $"?fromCityId={fromCity.Id}&fromCityName={from}" +
                  $"&toCityId={toCity.Id}&toCityName={to}" +
                  $"&onward={date}&doj={date}&ref=search";

        Console.WriteLine($"  [RedBus] URL: {url}");

        IPage? page = null;
        try
        {
            page = await _playwright.NewPageAsync();

            // Navigate to RedBus search results
            await page.GotoAsync(url, new() { 
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 30000 
            });

            // Wait for bus results to load
            // RedBus loads results dynamically — wait for at least one card
            Console.WriteLine("  [RedBus] Waiting for results to load...");
            try
            {
               await page.WaitForSelectorAsync(
                    "ul[data-autoid='exact'] li[role='button']",
                    new() { Timeout = 20000 }
                );
            }
            catch
            {
                // Maybe no buses found or page structure changed
                return $"No buses found from {from} to {to} on {date}, " +
                       "or the page took too long to load. Please try again.";
            }

            // Small extra wait for all cards to render
            await page.WaitForTimeoutAsync(2000);

            // Scrape all bus cards via aria-label (stable, doesn't depend on hash classnames)
           var busCards = await page.QuerySelectorAllAsync("ul[data-autoid='exact'] li[role='button']");

            if (busCards.Count == 0)
                return $"No buses found from {from} to {to} on {date}.";

            Console.WriteLine($"  [RedBus] Found {busCards.Count} buses.");

            var results = new StringBuilder();
            var ariaLabels = new List<string>(); 
            results.AppendLine($"Buses from {from} to {to} on {date}:");
            results.AppendLine($"Total found: {busCards.Count} buses\n");

            int count = 0;
            foreach (var card in busCards)
            {
                // aria-label has all the info cleanly
                var ariaLabel = await card.GetAttributeAsync("aria-label");
                if (string.IsNullOrWhiteSpace(ariaLabel)) continue;

                // Parse the aria-label into structured data
                var bus = ParseAriaLabel(ariaLabel);
                if (bus == null) continue;

                count++;

                ariaLabels.Add(ariaLabel);
                results.AppendLine($"{count}. {bus.OperatorName}");
                results.AppendLine($"   Type: {bus.BusType}");
                results.AppendLine($"   Departs: {bus.DepartureTime} → Arrives: {bus.ArrivalTime} ({bus.Duration})");
                results.AppendLine($"   Price: ₹{bus.Price} | Seats: {bus.Seats}");
                if (!string.IsNullOrEmpty(bus.Rating))
                    results.AppendLine($"   Rating: {bus.Rating}/5 ({bus.ReviewCount} reviews)");
                results.AppendLine();

                // Limit to top 10 to keep Gemini response manageable
                if (count >= 10) break;
            }

            if (count == 0)
                return $"Found bus listings but could not parse details. " +
                       "RedBus page structure may have changed.";

            results.AppendLine($"(Showing top {count} of {busCards.Count} results)");
            _session.OnSearchCompleted(page!, ariaLabels);
            page = null; // Don't close page in finally since we're storing it in session
            return results.ToString();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  [RedBus] Error: {ex.Message}");
            return $"Error fetching bus details: {ex.Message}";
        }
        finally
        {
            if (page != null)
            {
                Console.WriteLine("  [RedBus] Closing page due to error.");
                await page.CloseAsync();
            }
        }
    }

    /// <summary>
    /// Parses the aria-label string into a structured BusInfo object.
    /// Example label:
    /// "Neeta tours and travels, Bharat Benz A/C Seater (2+1). 
    ///  Departs 07:15, arrives 11:37. Duration 4h 22m. 
    ///  Available seats 30 Seats. Price 550 INR. Rated 4.5 out of 5."
    /// </summary>
    private static BusInfo? ParseAriaLabel(string label)
    {
        try
        {
            var bus = new BusInfo();

            // Operator name and bus type — before first period
            var firstPeriod = label.IndexOf('.');
            if (firstPeriod > 0)
            {
                var namePart = label[..firstPeriod];
                var commaIdx = namePart.IndexOf(',');
                if (commaIdx > 0)
                {
                    bus.OperatorName = namePart[..commaIdx].Trim();
                    bus.BusType      = namePart[(commaIdx + 1)..].Trim();
                }
                else
                {
                    bus.OperatorName = namePart.Trim();
                }
            }

            // Departure time
            var depMatch = Regex.Match(label, @"Departs\s+(\d{2}:\d{2})");
            if (depMatch.Success) bus.DepartureTime = depMatch.Groups[1].Value;

            // Arrival time
            var arrMatch = Regex.Match(label, @"arrives\s+(\d{2}:\d{2})");
            if (arrMatch.Success) bus.ArrivalTime = arrMatch.Groups[1].Value;

            // Duration
            var durMatch = Regex.Match(label, @"Duration\s+([\dh\s m]+?)\.");
            if (durMatch.Success) bus.Duration = durMatch.Groups[1].Value.Trim();

            // Seats
            var seatsMatch = Regex.Match(label, @"Available seats\s+(\d+)");
            if (seatsMatch.Success) bus.Seats = seatsMatch.Groups[1].Value;

            // Price
            var priceMatch = Regex.Match(label, @"Price\s+(\d+)\s+INR");
            if (priceMatch.Success) bus.Price = priceMatch.Groups[1].Value;

            // Rating
            var ratingMatch = Regex.Match(label, @"Rated\s+([\d.]+)\s+out of");
            if (ratingMatch.Success) bus.Rating = ratingMatch.Groups[1].Value;

            // Review count
            var reviewMatch = Regex.Match(label, @"Total reviewers\s+(\d+)");
            if (reviewMatch.Success) bus.ReviewCount = reviewMatch.Groups[1].Value;

            return string.IsNullOrEmpty(bus.OperatorName) ? null : bus;
        }
        catch
        {
            return null;
        }
    }
}