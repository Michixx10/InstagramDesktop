from http import HTTPStatus

from fastapi import Depends, FastAPI, Request
from fastapi.exceptions import RequestValidationError
from fastapi.responses import JSONResponse
from starlette.exceptions import HTTPException

from app.api.routes import router
from app.authentication.session_token import require_session_token
from app.models.common import ErrorDetail, ErrorResponse


def create_app(session_token: str) -> FastAPI:
    app = FastAPI(
        title="Instagram Desktop integration service",
        openapi_url=None,
        dependencies=[Depends(require_session_token)],
    )
    app.state.session_token = session_token
    app.include_router(router, prefix="/api")
    app.add_exception_handler(HTTPException, _http_error)
    app.add_exception_handler(RequestValidationError, _validation_error)
    app.add_exception_handler(Exception, _unexpected_error)
    return app


def _error(status: int, message: str) -> JSONResponse:
    body = ErrorResponse(error=ErrorDetail(code=HTTPStatus(status).name.lower(), message=message))
    return JSONResponse(body.model_dump(), status_code=status)


async def _http_error(_: Request, error: HTTPException) -> JSONResponse:
    return _error(error.status_code, str(error.detail))


async def _validation_error(_: Request, error: RequestValidationError) -> JSONResponse:
    # Names the bad fields but never echoes their values, which could be private.
    fields = ", ".join(".".join(map(str, item["loc"])) for item in error.errors())
    return _error(422, f"Invalid request: {fields}")


async def _unexpected_error(_: Request, __: Exception) -> JSONResponse:
    return _error(500, "The integration service hit an unexpected error.")
