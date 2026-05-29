using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Jarvis.Core.Enums;

namespace Jarvis.Core.Session;
/// <summary>
/// Holds the active Playwright page and booking progress
/// for a single booking session.
///
/// Lifecycle:
///   search_buses       → creates session, Step = SearchResults
///   initiate_booking   → Step = BpdpSelected
///   confirm_booking    → Step = Payment
///   cancel_booking     → session destroyed
///   10 min inactivity  → session auto-expired
///
/// Important:
///   This is RAM-only. If the app restarts or the browser crashes,
///   the page is gone. In that case, IsPageAlive() returns false
///   and the caller must restart the entire booking flow from scratch.
///   All user inputs (seat, boarding, passenger details) are recovered
///   from Gemini's conversation memory — not from here.
/// </summary>
public class SessionState : IAsyncDisposable
{
    // ── State ────────────────────────────────────────────────

    /// <summary>The live Playwright page. Null if no session is active.</summary>
    public IPage? ActivePage { get; private set; }

    /// <summary>Current step in the booking flow.</summary>
    public BookingStep CurrentStep { get; private set; } = BookingStep.None;

    /// <summary>
    /// Snapshot of bus results from search_buses.
    /// Stored so initiate_booking knows which bus index maps to which card.
    /// Format: list of aria-label strings, index = bus number shown to user.
    /// </summary>
    public IReadOnlyList<string> BusResults { get; private set; } = [];

    /// <summary>Timestamp of last booking activity. Used for auto-expiry.</summary>
    public DateTime? LastActivityAt { get; private set; }

    /// <summary>How long before an idle session is considered expired.</summary>
    private static readonly TimeSpan SessionTimeout = TimeSpan.FromMinutes(10);

    // ── Public API ───────────────────────────────────────────

    /// <summary>
    /// Returns true if the Playwright page is open and usable.
    /// If this returns false, the entire booking flow must restart.
    /// </summary>
    public bool IsPageAlive()
    {
        try
        {
            return ActivePage is not null && !ActivePage.IsClosed;
        }
        catch
        {
            // IsClosed can throw if the browser process died
            return false;
        }
    }

    /// <summary>
    /// Returns true if the session has been idle longer than SessionTimeout.
    /// Call this at the start of every booking tool to catch stale sessions.
    /// </summary>
    public bool IsExpired()
    {
        return LastActivityAt.HasValue &&
               DateTime.UtcNow - LastActivityAt.Value > SessionTimeout;
    }

    /// <summary>
    /// Returns true if a booking session is currently active and healthy.
    /// Convenience method: alive + not expired.
    /// </summary>
    public bool IsActive() => IsPageAlive() && !IsExpired();

    /// <summary>
    /// Called by search_buses after scraping results.
    /// Stores the page and bus list for downstream tools.
    /// </summary>
    public void OnSearchCompleted(IPage page, IReadOnlyList<string> busResults)
    {
        ActivePage = page ?? throw new ArgumentNullException(nameof(page));
        BusResults = busResults ?? throw new ArgumentNullException(nameof(busResults));
        CurrentStep = BookingStep.SearchResults;
        Touch();

        Console.WriteLine($"  [Session] Created. {busResults.Count} buses stored.");
    }

    /// <summary>
    /// Called by initiate_booking after seat + boarding/dropping selected.
    /// </summary>
    public void OnBpdpSelected()
    {
        EnsurePageAlive();
        CurrentStep = BookingStep.BpdpSelected;
        Touch();

        Console.WriteLine("  [Session] Step → BpdpSelected.");
    }

    /// <summary>
    /// Called by initiate_booking after seat selected (intermediate step).
    /// </summary>
    public void OnSeatSelected()
    {
        EnsurePageAlive();
        CurrentStep = BookingStep.SeatSelected;
        Touch();

        Console.WriteLine("  [Session] Step → SeatSelected.");
    }

    /// <summary>
    /// Called by confirm_booking after reaching payment page.
    /// </summary>
    public void OnPaymentReached()
    {
        EnsurePageAlive();
        CurrentStep = BookingStep.Payment;
        Touch();

        Console.WriteLine("  [Session] Step → Payment.");
    }

    /// <summary>
    /// Destroys the session: closes the browser page and resets all state.
    /// Safe to call even if the page is already closed or null.
    /// Called by cancel_booking tool or on expiry.
    /// </summary>
    public async ValueTask DestroyAsync(string reason = "")
    {
        var logReason = string.IsNullOrEmpty(reason) ? "" : $" Reason: {reason}";
        Console.WriteLine($"  [Session] Destroying session.{logReason}");

        try
        {
            if (ActivePage is not null && !ActivePage.IsClosed)
                await ActivePage.CloseAsync();
        }
        catch (Exception ex)
        {
            // Log but don't throw — cleanup should never crash the app
            Console.WriteLine($"  [Session] Warning: page close failed: {ex.Message}");
        }
        finally
        {
            Reset();
        }
    }

    /// <summary>
    /// IAsyncDisposable support — allows using 'await using' pattern.
    /// </summary>
    public async ValueTask DisposeAsync() => await DestroyAsync("disposed");

    // ── Private Helpers ──────────────────────────────────────

    /// <summary>Updates the last activity timestamp.</summary>
    private void Touch() => LastActivityAt = DateTime.UtcNow;

    /// <summary>Resets all state to defaults without closing anything.</summary>
    private void Reset()
    {
        ActivePage = null;
        CurrentStep = BookingStep.None;
        BusResults = [];
        LastActivityAt = null;
    }

    /// <summary>
    /// Throws if the page is not alive.
    /// Called before state transitions that require a live page.
    /// </summary>
    private void EnsurePageAlive()
    {
        if (!IsPageAlive())
            throw new InvalidOperationException(
                "Cannot update booking step — page is no longer alive.");
    }
}