using CourierManagementSystem.Api.Exceptions;
using CourierManagementSystem.Api.Models.DTOs;
using CourierManagementSystem.Api.Models.Entities;
using CourierManagementSystem.Api.Models.DTOs.Requests;
using CourierManagementSystem.Api.Models.DTOs.Responses;
using CourierManagementSystem.Api.Repositories;

namespace CourierManagementSystem.Api.Services;

public interface IDeliveryCreationService
{
    Task<DeliveryDto> CreateDeliveryAsync(DeliveryRequest request, long createdByUserId);
    Task<DeliveryDto> UpdateDeliveryAsync(long id, DeliveryRequest request);
}

public class DeliveryCreationService : IDeliveryCreationService
{
    private readonly IDeliveryRepository _deliveryRepository;
    private readonly IDeliveryPointService _deliveryPointService;
    private readonly IUserRepository _userRepository;
    private readonly IVehicleRepository _vehicleRepository;

    public DeliveryCreationService(
        IDeliveryRepository deliveryRepository,
        IDeliveryPointService deliveryPointService,
        IUserRepository userRepository,
        IVehicleRepository vehicleRepository)
    {
        _deliveryRepository = deliveryRepository;
        _deliveryPointService = deliveryPointService;
        _userRepository = userRepository;
        _vehicleRepository = vehicleRepository;
    }

    public async Task<DeliveryDto> CreateDeliveryAsync(DeliveryRequest request, long createdByUserId)
    {
        var delivery = new Delivery
        {
            CourierId = request.CourierId!.Value,
            VehicleId = request.VehicleId!.Value,
            CreatedById = createdByUserId,
            DeliveryDate = request.DeliveryDate,
            TimeStart = request.TimeStart,
            TimeEnd = request.TimeEnd,
            Status = DeliveryStatus.planned,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        await _deliveryRepository.CreateAsync(delivery);
        await _deliveryRepository.SaveChangesAsync();

        await _deliveryPointService.CreateDeliveryPointsAsync(delivery.Id, request.Points);

        var createdDelivery = await _deliveryRepository.GetByIdWithDetailsAsync(delivery.Id);
        return DeliveryDto.From(createdDelivery!);
    }

    public async Task<DeliveryDto> UpdateDeliveryAsync(long id, DeliveryRequest request)
    {
        var delivery = await _deliveryRepository.GetByIdWithDetailsAsync(id);
        if (delivery == null) throw new NotFoundException("Delivery", id);

        delivery.CourierId = request.CourierId!.Value;
        delivery.VehicleId = request.VehicleId!.Value;
        delivery.DeliveryDate = request.DeliveryDate;
        delivery.TimeStart = request.TimeStart;
        delivery.TimeEnd = request.TimeEnd;
        delivery.UpdatedAt = DateTime.UtcNow;

        await _deliveryPointService.UpdateDeliveryPointsAsync(delivery.Id, request.Points);

        await _deliveryRepository.UpdateAsync(delivery);
        await _deliveryRepository.SaveChangesAsync();

        var updatedDelivery = await _deliveryRepository.GetByIdWithDetailsAsync(delivery.Id);
        return DeliveryDto.From(updatedDelivery!);
    }
}