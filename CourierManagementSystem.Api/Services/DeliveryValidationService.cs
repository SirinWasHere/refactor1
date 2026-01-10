using CourierManagementSystem.Api.Exceptions;
using CourierManagementSystem.Api.Models.DTOs;
using CourierManagementSystem.Api.Models.Entities;
using CourierManagementSystem.Api.Models.DTOs.Requests;
using CourierManagementSystem.Api.Models.DTOs.Responses;
using CourierManagementSystem.Api.Repositories;

namespace CourierManagementSystem.Api.Services;

public interface IDeliveryValidationService
{
    Task ValidateDeliveryRequestAsync(DeliveryRequest request, long? excludeDeliveryId = null);
    Task ValidateForUpdateAsync(Delivery delivery, DeliveryRequest request);
    Task ValidateTimeWindowAsync(DeliveryRequest request);
    Task ValidateRouteTimeAsync(DeliveryRequest request);
    Task ValidateVehicleCapacityAsync(DeliveryRequest request, long? excludeDeliveryId = null);
}

public class DeliveryValidationService
{
    private readonly IUserRepository _userRepository;
    private readonly IVehicleRepository _vehicleRepository;
    private readonly IProductRepository _productRepository;
    private readonly IDeliveryRepository _deliveryRepository;
    private readonly IOpenStreetMapService _openStreetMapService;

    public DeliveryValidationService(
        IUserRepository userRepository,
        IVehicleRepository vehicleRepository,
        IProductRepository productRepository,
        IDeliveryRepository deliveryRepository,
        IOpenStreetMapService openStreetMapService)
    {
        _userRepository = userRepository;
        _vehicleRepository = vehicleRepository;
        _productRepository = productRepository;
        _deliveryRepository = deliveryRepository;
        _openStreetMapService = openStreetMapService;
    }

    public async Task ValidateForUpdateAsync(Delivery delivery, DeliveryRequest request)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var daysUntilDelivery = delivery.DeliveryDate.DayNumber - today.DayNumber;

        if (daysUntilDelivery < 3)
        {
            throw new ValidationException("Нельзя редактировать доставку менее чем за 3 дня до даты доставки");
        }
    }

    private async Task ValidateCourierAsync(long? courierId)
    {
        if (!courierId.HasValue)
            throw new ValidationException("Курьер обязателен для создания доставки");

        var courier = await _userRepository.GetByIdAsync(courierId.Value);
        if (courier == null || courier.Role != UserRole.courier)
            throw new ValidationException("Пользователь не является курьером");
    }

    private async Task ValidateVehicleAsync(long? vehicleId)
    {
        if (!vehicleId.HasValue)
            throw new ValidationException("Машина обязательна для создания доставки");

        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId.Value);
        if (vehicle == null)
            throw new ValidationException("Транспортное средство не найдено");
    }

    private static void ValidateTimeWindow(DeliveryRequest request)
    {
        if (request.TimeStart >= request.TimeEnd)
            throw new ValidationException("Время начала должно быть раньше времени окончания");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.DeliveryDate < today)
            throw new ValidationException("Дата доставки не может быть в прошлом");
    }

    private async Task ValidateRouteTimeAsync(DeliveryRequest request)
        {
            if (request.Points.Count < 2)
            {
                return;
            }

            var firstPoint = request.Points.First();
            var lastPoint = request.Points.Last();

            var distance = await _openStreetMapService.CalculateDistanceAsync(
                firstPoint.Latitude,
                firstPoint.Longitude,
                lastPoint.Latitude,
                lastPoint.Longitude);

            const decimal speedKmPerHour = 60m;
            var requiredHours = distance / speedKmPerHour;
            var travelMinutes = (int)Math.Ceiling((double)(requiredHours * 60m));
            var bufferMinutes = request.Points.Count * 30;
            var totalRequiredMinutes = travelMinutes + bufferMinutes;

            var availableMinutes = (int)(request.TimeEnd.ToTimeSpan() - request.TimeStart.ToTimeSpan()).TotalMinutes;

            if (totalRequiredMinutes > availableMinutes)
            {
                throw new ValidationException(
                    $"Недостаточно времени для выполнения маршрута. Требуется: {totalRequiredMinutes} мин, доступно: {availableMinutes} мин. Расстояние: {distance} км");
            }
        }

    private async Task ValidateVehicleCapacityAsync(DeliveryRequest request, Vehicle vehicle, long? excludeDeliveryId)
    {
        if (!request.Points.Any())
        {
            throw new ValidationException("Точки маршрута обязательны");
        }

        var productQuantities = new Dictionary<long, int>();

        foreach (var point in request.Points)
        {
            foreach (var productRequest in point.Products)
            {
                if (productRequest.Quantity <= 0)
                {
                    throw new ValidationException("Количество товара должно быть положительным");
                }

                if (productQuantities.ContainsKey(productRequest.ProductId))
                {
                    productQuantities[productRequest.ProductId] += productRequest.Quantity;
                }
                else
                {
                    productQuantities[productRequest.ProductId] = productRequest.Quantity;
                }
            }
        }

        if (productQuantities.Count == 0)
        {
            throw new ValidationException("Товары для доставки не указаны");
        }

        decimal totalWeight = 0m;
        decimal totalVolume = 0m;

        foreach (var kvp in productQuantities)
        {
            var product = await _productRepository.GetByIdAsync(kvp.Key);
            if (product == null)
            {
                throw new ValidationException($"Товар с ID {kvp.Key} не найден");
            }

            totalWeight += product.Weight * kvp.Value;
            totalVolume += product.GetVolume() * kvp.Value;
        }

        decimal existingWeight = 0m;
        decimal existingVolume = 0m;

        var overlappingDeliveries = await _deliveryRepository.GetByDateVehicleAndOverlappingTimeAsync(
            request.DeliveryDate,
            vehicle.Id,
            request.TimeStart,
            request.TimeEnd,
            excludeDeliveryId);

        foreach (var delivery in overlappingDeliveries)
        {
            var details = await _deliveryRepository.GetByIdWithDetailsAsync(delivery.Id);
            if (details == null)
            {
                continue;
            }

            foreach (var point in details.DeliveryPoints)
            {
                foreach (var product in point.DeliveryPointProducts)
                {
                    existingWeight += product.Product.Weight * product.Quantity;
                    existingVolume += product.Product.GetVolume() * product.Quantity;
                }
            }
        }

        var totalRequiredWeight = existingWeight + totalWeight;
        var totalRequiredVolume = existingVolume + totalVolume;

        if (totalRequiredWeight > vehicle.MaxWeight)
        {
            throw new ValidationException(
                $"Превышена грузоподъемность машины в период {request.TimeStart}-{request.TimeEnd}. " +
                $"Максимум: {vehicle.MaxWeight} кг, требуется: {totalRequiredWeight} кг " +
                $"(пересекающиеся доставки: {existingWeight} кг, новые: {totalWeight} кг)");
        }

        if (totalRequiredVolume > vehicle.MaxVolume)
        {
            throw new ValidationException(
                $"Превышен объем машины в период {request.TimeStart}-{request.TimeEnd}. " +
                $"Максимум: {vehicle.MaxVolume} м³, требуется: {totalRequiredVolume} м³ " +
                $"(пересекающиеся доставки: {existingVolume} м³, новые: {totalVolume} м³)");
        }
    }
}