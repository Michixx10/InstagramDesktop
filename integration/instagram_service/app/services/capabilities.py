from app.models.capabilities import CapabilityStatus, FeatureCapability

# A feature leaves "unsupported" only after it was verified against a real account.
_FEATURES = (
    "home_feed",
    "interactions",
    "profiles",
    "stories",
    "reels",
    "messages",
    "explore",
    "search",
    "uploads",
    "notifications",
    "notes",
    "live",
    "calls",
)


def list_capabilities() -> list[FeatureCapability]:
    return [
        FeatureCapability(feature=feature, status=CapabilityStatus.UNSUPPORTED)
        for feature in _FEATURES
    ]
