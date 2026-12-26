from fastapi import APIRouter

from app.models.capabilities import CapabilitiesResponse
from app.models.common import HealthResponse
from app.services.capabilities import list_capabilities

router = APIRouter()


@router.get("/health")
async def health() -> HealthResponse:
    return HealthResponse()


@router.get("/capabilities")
async def capabilities() -> CapabilitiesResponse:
    return CapabilitiesResponse(features=list_capabilities())
