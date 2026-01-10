using CourierManagementSystem.Api.Exceptions;
using CourierManagementSystem.Api.Models.DTOs;
using CourierManagementSystem.Api.Models.Entities;
using CourierManagementSystem.Api.Models.DTOs.Requests;
using CourierManagementSystem.Api.Models.DTOs.Responses;
using CourierManagementSystem.Api.Repositories;

namespace CourierManagementSystem.Api.Services;


public interface IDeliveryGenerationService
{
    Task GenerateDeliveriesAsync(GenerateDeliveriesRequest request, long createdByUserId);
}

public class DeliveryGenerationService : IDeliveryGenerationService
{
     private readonly IDeliveryCreationService _deliveryCreationService;
    private readonly IUserRepository _userRepository;
    private readonly IVehicleRepository _vehicleRepository;
    private readonly ILogger<DeliveryGenerationService> _logger;

    public DeliveryGenerationService(
        IDeliveryCreationService deliveryCreationService,
        IUserRepository userRepository,
        IVehicleRepository vehicleRepository,
        ILogger<DeliveryGenerationService> logger)
    {
        _deliveryCreationService = deliveryCreationService;
        _userRepository = userRepository;
        _vehicleRepository = vehicleRepository;
        _logger = logger;
    }

    public async Task GenerateDeliveriesAsync(GenerateDeliveriesRequest request, long createdByUserId)
    {
        var response = new GenerateDeliveriesResponse
        {
            TotalGenerated = 0,
            ByDate = new Dictionary<DateOnly, GenerationResultByDate>()
        };

        foreach (var (date, routes) in request.DeliveryData)
        {
            var resultByDate = new GenerationResultByDate
            {
                GeneratedCount = 0,
                Deliveries = new List<DeliveryDto>(),
                Warnings = new List<string>()
            };

            var couriers = await _userRepository.GetAllCouriersAsync();
            var vehicles = await _vehicleRepository.GetAllAsync();

            if (!couriers.Any())
            {
                resultByDate.Warnings.Add("Нет доступных курьеров");
            }

            if (!vehicles.Any())
            {
                resultByDate.Warnings.Add("Нет доступных машин");
            }

            var routeIndex = 0;

            foreach (var route in routes)
            {
                if (!couriers.Any() || !vehicles.Any())
                {
                    resultByDate.Warnings.Add("Недостаточно ресурсов для создания доставок");
                    break;
                }

                if (routeIndex >= 9)
                {
                    resultByDate.Warnings.Add("Слишком много маршрутов для одного дня");
                    break;
                }

                var courier = couriers[routeIndex % couriers.Count];
                var vehicle = vehicles[routeIndex % vehicles.Count];

                var timeStart = new TimeOnly(9, 0).AddHours(routeIndex);
                var timeEnd = new TimeOnly(18, 0);

                var points = route.Route
                    .Select((point, index) => new DeliveryPointRequest
                    {
                        Sequence = point.Sequence ?? index + 1,
                        Latitude = point.Latitude,
                        Longitude = point.Longitude,
                        Products = ((point.Products != null && point.Products.Any()) ? point.Products : route.Products)
                            .Select(prod => new DeliveryProductRequest
                            {
                                ProductId = prod.ProductId,
                                Quantity = prod.Quantity
                            })
                            .ToList()
                    })
                    .ToList();

                if (!points.Any() || points.All(p => p.Products == null || !p.Products.Any()))
                {
                    resultByDate.Warnings.Add("Маршрут пропущен: отсутствуют товары для доставки");
                    routeIndex++;
                    continue;
                }

                var deliveryRequest = new DeliveryRequest
                {
                    CourierId = courier.Id,
                    VehicleId = vehicle.Id,
                    DeliveryDate = date,
                    TimeStart = timeStart,
                    TimeEnd = timeEnd,
                    Points = points
                };

                try
                {
                    var delivery = await _creationService.CreateDeliveryAsync(deliveryRequest, createdByUserId);
                    resultByDate.Deliveries.Add(delivery);
                    resultByDate.GeneratedCount++;
                    response.TotalGenerated++;
                }
                catch (ValidationException vex)
                {
                    resultByDate.Warnings.Add($"Ошибка валидации: {vex.Message}");
                }
                catch (Exception ex)
                {
                    resultByDate.Warnings.Add($"Не удалось создать доставку: {ex.Message}");
                }

                routeIndex++;
            }

            if (resultByDate.Warnings.Count == 0)
            {
                resultByDate.Warnings = null;
            }

            response.ByDate[date] = resultByDate;
        }

        return response;
    }
}