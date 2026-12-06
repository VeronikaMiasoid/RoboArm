#pragma once

#include <cstddef>

namespace ble_uart {

void init();

bool isConnected();

void send(const char* text);

bool readLine(char* out, size_t maxLen);

}  
