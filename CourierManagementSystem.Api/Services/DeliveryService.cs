using CourierManagementSystem.Api.Exceptions;
using CourierManagementSystem.Api.Models.DTOs;
using CourierManagementSystem.Api.Models.Entities;
using CourierManagementSystem.Api.Models.DTOs.Requests;
using CourierManagementSystem.Api.Models.DTOs.Responses;
using CourierManagementSystem.Api.Repositories;

namespace CourierManagementSystem.Api.Services;

public class DeliveryService : IDeliveryService
{
    private readonly IDeliveryRepository _deliveryRepository;
    private readonly IDeliveryCreationService _creationService;
    private readonly IDeliveryValidationService _validationService;
    private readonly IDeliveryGenerationService _generationService;

    public DeliveryService(
        IDeliveryRepository deliveryRepository,
        IDeliveryCreationService creationService,
        IDeliveryValidationService validationService,
        IDeliveryGenerationService generationService)
    {
        _deliveryRepository = deliveryRepository;
        _creationService = creationService;
        _validationService = validationService;
        _generationService = generationService;
    }

    public async Task<List<DeliveryDto>> GetAllDeliveriesAsync(DateOnly? date, long? courierId, DeliveryStatus? status)
    {
        List<Delivery> deliveries;

        if (date.HasValue && courierId.HasValue)
        {
            deliveries = await _deliveryRepository.GetByDeliveryDateAndCourierIdWithDetailsAsync(date.Value, courierId.Value);
        }
        else if (date.HasValue && status.HasValue)
        {
            deliveries = await _deliveryRepository.GetByDeliveryDateAndStatusWithDetailsAsync(date.Value, status.Value);
        }
        else if (date.HasValue)
        {
            deliveries = await _deliveryRepository.GetByDeliveryDateWithDetailsAsync(date.Value);
        }
        else if (courierId.HasValue)
        {
            deliveries = await _deliveryRepository.GetByCourierWithDetailsAsync(courierId.Value);
        }
        else if (status.HasValue)
        {
            deliveries = await _deliveryRepository.GetByStatusWithDetailsAsync(status.Value);
        }
        else
        {
            deliveries = await _deliveryRepository.GetAllAsync();
            // Load details manually for all deliveries
            var deliveryIds = deliveries.Select(d => d.Id).ToList();
            deliveries = new List<Delivery>();
            foreach (var id in deliveryIds)
            {
                var delivery = await _deliveryRepository.GetByIdWithDetailsAsync(id);
                if (delivery != null)
                    deliveries.Add(delivery);
            }
        }

        return deliveries.Select(DeliveryDto.From).ToList();
    }

    public async Task<DeliveryDto> GetDeliveryByIdAsync(long id)
    {
        var delivery = await _deliveryRepository.GetByIdWithDetailsAsync(id);
        return delivery == null ? throw new NotFoundException("Delivery", id) : DeliveryDto.From(delivery);
    }

    public async Task<DeliveryDto> CreateDeliveryAsync(DeliveryRequest request, long createdByUserId)
    {
        await _validationService.ValidateDeliveryRequestAsync(request);
        return await _creationService.CreateDeliveryAsync(request, createdByUserId);
    }

    public async Task<DeliveryDto> UpdateDeliveryAsync(long id, DeliveryRequest request)
    {
        var delivery = await _deliveryRepository.GetByIdAsync(id);
        if (delivery == null) throw new NotFoundException("Delivery", id);
        
        await _validationService.ValidateForUpdateAsync(delivery, request);
        await _validationService.ValidateDeliveryRequestAsync(request, id);
        
        return await _creationService.UpdateDeliveryAsync(id, request);
    }

    public async Task DeleteDeliveryAsync(long id)
    {
        var delivery = await _deliveryRepository.GetByIdAsync(id);
        if (delivery == null) throw new NotFoundException("Delivery", id);
        
        if (delivery.DeliveryDate < DateOnly.FromDateTime(DateTime.UtcNow))
            throw new ValidationException("Нельзя удалить доставку из прошлого");
            
        await _deliveryRepository.DeleteAsync(delivery);
        await _deliveryRepository.SaveChangesAsync();
    }

    public async Task<GenerateDeliveriesResponse> GenerateDeliveriesAsync(GenerateDeliveriesRequest request, long createdByUserId)
    {
        return await _generationService.GenerateDeliveriesAsync(request, createdByUserId);
    }

    private async Task<User> EnsureCourierAsync(long? courierId)
    {
        if (!courierId.HasValue)
        {
            throw new ValidationException("Курьер обязателен для создания доставки");
        }

        var courier = await _userRepository.GetByIdAsync(courierId.Value);
        if (courier == null || courier.Role != UserRole.courier)
        {
            throw new ValidationException("Пользователь не является курьером");
        }

        return courier;
    }

    private async Task<Vehicle> EnsureVehicleAsync(long? vehicleId)
    {
        if (!vehicleId.HasValue)
        {
            throw new ValidationException("Машина обязательна для создания доставки");
        }

        var vehicle = await _vehicleRepository.GetByIdAsync(vehicleId.Value);
        if (vehicle == null)
        {
            throw new ValidationException("Транспортное средство не найдено");
        }

        return vehicle;
    }
}