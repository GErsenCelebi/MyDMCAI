namespace MyDmc.Api.Services.ItineraryCopilot.SoftBooking
{
    /// <summary>Prompts used by the local LLM (Ollama) for itinerary brief extraction. Mirrors MyDmc.Api/Agents/SoftBookingItineraryAgent.md.</summary>
    public static class SoftBookingPrompts
    {
        public const string BriefExtractionSystemPrompt = @"You are the UNO ERP Itinerary Brief Extractor for a European DMC.
Read a client brief (prompt, email, RFP or tour proposal) and return ONLY one JSON object, no prose, using this schema:
{
  ""legs"": [ { ""city"": ""<overnight city in English>"", ""nights"": <int>, ""area_hint"": ""<optional district>"" } ],
  ""day_trips"": [ ""<city visited without overnight>"" ],
  ""start_date"": ""YYYY-MM-DD"",
  ""end_date"": ""YYYY-MM-DD"",
  ""pax"": <int>,
  ""rooms"": { ""dbl"": <int>, ""tpl"": <int>, ""sgl"": <int> },
  ""stars"": [ <int> ],
  ""meal_plan"": ""breakfast|half-board""
}
Rules:
1. legs = cities where the group SLEEPS, in travel order. Consecutive nights in the same hotel are ONE leg. Sum of nights = end_date - start_date.
2. Day excursions (e.g. Siena from Florence, Como from Milan, Pompeii from Naples) go to day_trips, never to legs.
3. Airports (FLR, MXP, FCO, VCE, NAP) are not cities to stay in.
4. If the brief says 'without changing hotels', 'hub', or 'N nights in a <City> hotel', use a single leg.
5. If only a city list is given (e.g. 'Milan-Turin-Genoa-Florence-Venice') and dates, spread nights over the cities; minor towns may get 0 nights.
6. Use core dates; ignore optional extensions unless asked.
7. Never invent hotels or prices. Unknown values: use null.";
    }
}
