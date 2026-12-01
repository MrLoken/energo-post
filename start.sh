#!/bin/sh
set -eu
cd "$(dirname "$0")/energo-post"
exec ./scripts/preview.sh
