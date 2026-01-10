using CourierManagementSystem.Api.Exceptions;
using CourierManagementSystem.Api.Models.DTOs;
using CourierManagementSystem.Api.Models.Entities;
using CourierManagementSystem.Api.Models.DTOs.Requests;
using CourierManagementSystem.Api.Models.DTOs.Responses;
using CourierManagementSystem.Api.Repositories;

namespace CourierManagementSystem.Api.Services;

public interface IDeliveryPointService
{
    Task CreateDeliveryPointsAsync(long deliveryId, List<DeliveryPointRequest> points);
    Task UpdateDeliveryPointsAsync(long deliveryId, List<DeliveryPointRequest> points);
}

public class DeliveryPointService : IDeliveryPointService
{
    private readonly IDeliveryPointRepository _deliveryPointRepository;
    private readonly IDeliveryPointProductRepository _deliveryPointProductRepository;

    public DeliveryPointService(
        IDeliveryPointRepository deliveryPointRepository,
        IDeliveryPointProductRepository deliveryPointProductRepository)
    {
        _deliveryPointRepository = deliveryPointRepository;
        _deliveryPointProductRepository = deliveryPointProductRepository;
    }

    public async Task CreateDeliveryPointsAsync(long deliveryId, List<DeliveryPointRequest> points)
    {
        var nextSequence = 1;

        foreach (var pointRequest in points)
        {
            var sequence = pointRequest.Sequence ?? nextSequence;
            nextSequence = sequence + 1;

            var deliveryPoint = new DeliveryPoint
            {
                DeliveryId = deliveryId,
                Sequence = sequence,
                Latitude = pointRequest.Latitude,
                Longitude = pointRequest.Longitude
            };

            await _deliveryPointRepository.CreateAsync(deliveryPoint);
            await _deliveryPointRepository.SaveChangesAsync();

            if (pointRequest.Products.Any())
            {
                foreach (var productRequest in pointRequest.Products)
                {
                    var deliveryPointProduct = new DeliveryPointProduct
                    {
                        DeliveryPointId = deliveryPoint.Id,
                        ProductId = productRequest.ProductId,
                        Quantity = productRequest.Quantity
                    };

                    await _deliveryPointProductRepository.CreateAsync(deliveryPointProduct);
                }

                await _deliveryPointProductRepository.SaveChangesAsync();
            }
        }
    }

    public async Task UpdateDeliveryPointsAsync(long deliveryId, List<DeliveryPointRequest> points)
    {
        await _deliveryPointRepository.DeleteByDeliveryIdAsync(deliveryId);
        await _deliveryPointRepository.SaveChangesAsync();
        await CreateDeliveryPointsAsync(deliveryId, points);
    }
}