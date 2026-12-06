"""Check C1: the uv workspace with no root project installs every member."""

import importlib

import pytest


@pytest.mark.parametrize("name", ["ap2_mandates", "flitt_ap2_layer", "mock_client"])
def test_member_imports(name: str) -> None:
    assert importlib.import_module(name).__name__ == name
