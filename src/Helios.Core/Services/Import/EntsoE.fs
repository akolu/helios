namespace Helios.Core.Services

open Helios.Core.Repository
open Helios.Core.DataProviders.ApiClients.EntsoEClient
open Microsoft.Extensions.Configuration
open Microsoft.Extensions.Logging
open System
open Helios.Core.Utils
open Helios.Core.HttpHandler
open Helios.Core.Models

type EntsoEImport =
    { repositories: Repositories
      client: EntsoE
      config: IConfiguration
      logger: ILogger }

    member this.Import(fromDate: DateTimeOffset, toDate: DateTimeOffset) : Result<unit, string> =
        this.logger.LogInformation(sprintf "Importing ENTSO-E data from date %A to %A" fromDate toDate)

        this.client
        |> getDayAheadPrices (fromDate, toDate)
        |> Result.map (fun response ->
            this.logger.LogInformation(sprintf "Successfully got ENTSO-E data from %A to %A" fromDate toDate)

            let prices =
                response
                |> ElectricitySpotPrice.fromEntsoETransmissionDayAheadPricesResponse this.logger
                |> List.filter (fun x -> x.Time >= fromDate && x.Time <= toDate)

            this.logger.LogInformation "Successfully parsed data from ENTSO-E response"
            prices |> List.iter (fun x -> this.logger.LogDebug(sprintf "%A" (x.ToString())))

            this.repositories.ElectricitySpotPrice.Save prices
            this.logger.LogInformation(sprintf "Saved %d ENTSO-E prices to database" prices.Length))
        |> Result.mapError (fun err ->
            this.logger.LogError(sprintf "ENTSO-E import failed for %A..%A: %s" fromDate toDate err)
            err)

    static member Init(repositories: Repositories, logger: ILogger, config: IConfiguration) =
        { repositories = repositories
          client =
            EntsoE.Init
                { HttpClient = HttpHandler()
                  Logger = logger
                  SecurityToken = config.GetSection("EntsoE").["SecurityToken"] }
          config = config
          logger = logger }
