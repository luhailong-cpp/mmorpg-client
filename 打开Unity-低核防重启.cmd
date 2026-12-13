@echo off
chcp 65001 >nul
setlocal
set "DOTNET_PROCESSOR_COUNT=2"
set "NUMBER_OF_PROCESSORS=4"
set "OMP_NUM_THREADS=2"
set "RAYON_NUM_THREADS=2"
set "COMPlus_GCHeapCount=2"
echo 正在以 4/32 核限流 (0x55) + BelowNormal + 单导入线程启动 Unity 7 编辑器...
start "Unity7-Safe" /affinity 55 /belownormal "E:\u3d\7000.0.0a22\Editor\Unity.exe" -projectPath "%~dp0." -job-worker-count 2 -desiredWorkerCount 1 -standbyWorkerCount 1 -idleWorkerShutdownDelay 1000
endlocal
