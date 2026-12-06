cmake_minimum_required(VERSION 3.13)

set(CMAKE_C_STANDARD 11)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_EXPORT_COMPILE_COMMANDS ON)

if(WIN32)
    set(USERHOME $ENV{USERPROFILE})
else()
    set(USERHOME $ENV{HOME})
endif()
set(sdkVersion 2.3.0)
set(toolchainVersion 15_2_Rel1)
set(picotoolVersion 2.3.0)
set(picoVscode ${USERHOME}/.pico-sdk/cmake/pico-vscode.cmake)
if (EXISTS ${picoVscode})
    include(${picoVscode})
endif()

set(PICO_BOARD pico2_w CACHE STRING "Board type")

include(pico_sdk_import.cmake)

project(roboarm C CXX ASM)

pico_sdk_init()

add_executable(roboarm roboarm.cpp pca9685.cpp ble_uart.cpp)

pico_set_program_name(roboarm "roboarm")
pico_set_program_version(roboarm "0.1")

pico_enable_stdio_uart(roboarm 0)
pico_enable_stdio_usb(roboarm 1)

target_link_libraries(roboarm
        pico_stdlib
        hardware_i2c
        pico_cyw43_arch_poll
        pico_btstack_ble
        pico_btstack_cyw43)

target_compile_definitions(roboarm PRIVATE CYW43_LWIP=0)        

pico_btstack_make_gatt_header(roboarm PRIVATE "${CMAKE_CURRENT_LIST_DIR}/robo_gatt.gatt")

target_include_directories(roboarm PRIVATE
        ${CMAKE_CURRENT_LIST_DIR}
)

pico_add_extra_outputs(roboarm)

