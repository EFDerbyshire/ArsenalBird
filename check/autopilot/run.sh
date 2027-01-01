#!/bin/sh
# Lets SmoothAutopilot's own control laws fly src/Flight.cs. Needs its repository beside this folder, or its place as the first argument.
cd "$(dirname "$0")"; mkdir -p obj
sed '/^internal static class Route/,$d' "${1:-../../../smoothautopilot}/src/ControlLaws.cs" > obj/Laws.cs
dotnet run
