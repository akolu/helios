open Helios.Core.Main
open Helios.Console.ConsoleUI.Commands
open Helios.Console.ConsoleUI.UI
open Spectre.Console
open System.Threading
open Microsoft.Extensions.Logging
open System

type State = { App: App }

let LOG_LEVEL = LogLevel.Information

// Fall back to yesterday (not today) so a first-run user doesn't accidentally ask for
// future-dated data that the upstream APIs haven't published yet.
let suggestNextDay (latest: DateTimeOffset option) =
    latest
    |> Option.map (fun d -> d.AddDays(1))
    |> Option.defaultValue (DateTimeOffset.Now.AddDays(-1))

let reportImportResult source result =
    match result with
    | Ok () -> ()
    | Error err ->
        AnsiConsole.MarkupLine(sprintf "[red]%s import failed: %s[/]" source (Markup.Escape err))

let rec mainLoop state =
    match mainPrompt () with
    | Import ->
        match importPrompt () with
        | FusionSolar ->
            let dateFrom = askDate "Date from " (suggestNextDay state.App.Latest.FusionSolar)
            let dateTo = askDate "Date to " DateTimeOffset.Now
            let diff = (dateTo - dateFrom).Days
            let mutable failures = 0

            AnsiConsole
                .Status()
                .Start(
                    (sprintf "Importing FusionSolar: %O (1/%d)" dateFrom (diff + 1)),
                    fun ctx ->
                        ctx.Spinner <- Spinner.Known.Dots
                        ctx.SpinnerStyle <- Style.Parse("green")

                        for i in 0..diff do
                            let date = dateFrom.AddDays(float i)

                            match state.App.Services.FusionSolar.Import date with
                            | Ok () -> ()
                            | Error err ->
                                failures <- failures + 1

                                AnsiConsole.MarkupLine(
                                    sprintf
                                        "[red]FusionSolar import failed for %O: %s[/]"
                                        date
                                        (Markup.Escape err)
                                )

                            ctx.Status <- (sprintf "Importing FusionSolar: %O (%d/%d)" date (i + 1) (diff + 1))
                            ctx.Refresh()

                            if i < diff then
                                Thread.Sleep(1 * 60 * 1000)
                )

            if failures > 0 then
                AnsiConsole.MarkupLine(
                    sprintf "[yellow]%d of %d FusionSolar days failed; the rest were saved.[/]" failures (diff + 1)
                )

        | EntsoE ->
            state.App.Services.EntsoE.Import(
                askDate "Date from " (suggestNextDay state.App.Latest.EntsoE),
                askDate "Date to " DateTimeOffset.Now
            )
            |> reportImportResult "ENTSO-E"
        | Fingrid ->
            match csvPrompt with
            | None -> AnsiConsole.MarkupLine("[red]No CSV files found in the current directory[/]")
            | Some csvPath ->
                state.App.Services.Fingrid.Import csvPath
                |> reportImportResult "Fingrid"

        mainLoop (state)
    | Report ->
        match reportPrompt () with
        | EnergySavings ->
            state.App.Services.Reporting.EnergySavings()
            |> reportTable (
                [| "Time"
                   "Consumption"
                   "Production"
                   "Surplus"
                   "Spot price"
                   "Savings"
                   "Savings acc"
                   "Sold to grid" |],
                (fun row ->
                    [ row.Time.LocalDateTime.ToString()
                      row.Consumption.ToString("0.00")
                      row.Production.ToString("0.00")
                      row.Surplus.ToString("0.00")
                      row.SpotPrice.ToString("0.00")
                      row.Savings.ToString("0.00")
                      row.SavingsAcc.ToString("0.00")
                      row.SoldToGrid.ToString("0.00") ])
            )
        | EnergyConsumption ->
            state.App.Services.Reporting.EnergyConsumption()
            |> reportTable (
                [| "Month/Year"
                   "Net consumption"
                   "Avg spot price"
                   "Weighted avg"
                   "Amount paid"
                   "Transmission fee"
                   "Net total" |],
                (fun row ->
                    [ row.Date.ToString()
                      row.NetConsumption.ToString("0.00")
                      row.AverageSpotPrice.ToString("0.00")
                      row.WeightedPriceVat0.ToString("0.00")
                      row.AmountPaid.ToString("0.00")
                      row.TransmissionCosts.ToString("0.00")
                      row.NetTotal.ToString("0.00") ])
            )

        mainLoop (state)
    | Quit ->
        let confirm = AnsiConsole.Confirm("Are you sure you want to quit?")
        if confirm then () else mainLoop (state)

[<EntryPoint>]
let main argv =
    figlet ()

    let helios =
        match argv with
        | [| dbPath |] -> App.Init(LOG_LEVEL, dbPath)
        | _ -> App.Init(LOG_LEVEL)

    mainLoop ({ App = helios })
    0
