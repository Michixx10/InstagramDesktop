from enum import StrEnum

from pydantic import BaseModel


class CapabilityStatus(StrEnum):
    UNSUPPORTED = "unsupported"
    WEB_VIEW = "web_view"
    PARTIAL = "partial"
    NATIVE = "native"


class FeatureCapability(BaseModel):
    feature: str
    status: CapabilityStatus


class CapabilitiesResponse(BaseModel):
    features: list[FeatureCapability]
