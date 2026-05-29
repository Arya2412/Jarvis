namespace Jarvis.Core.Enums;

public enum BookingStep
{
    None,
    SearchResults,    // search_buses ran, page open on results
    SeatSelected,     // seat has been selected on the page
    BpdpSelected,     // boarding + dropping point selected
    Payment           // reached payment page
}