#include "ble_uart.h"

#include <cstdio>
#include <cstring>
#include "btstack.h"
#include "robo_gatt.h"   

namespace ble_uart {
namespace {

constexpr uint16_t RX_HANDLE = ATT_CHARACTERISTIC_6E400002_B5A3_F393_E0A9_E50E24DCCA9E_01_VALUE_HANDLE;
constexpr uint16_t TX_HANDLE = ATT_CHARACTERISTIC_6E400003_B5A3_F393_E0A9_E50E24DCCA9E_01_VALUE_HANDLE;
constexpr uint16_t TX_CCC_HANDLE = ATT_CHARACTERISTIC_6E400003_B5A3_F393_E0A9_E50E24DCCA9E_01_CLIENT_CONFIGURATION_HANDLE;

const uint8_t ADV_DATA[] = {
    0x02, BLUETOOTH_DATA_TYPE_FLAGS, 0x06,
    0x08, BLUETOOTH_DATA_TYPE_COMPLETE_LOCAL_NAME, 'R', 'o', 'b', 'o', 'A', 'r', 'm',
    0x11, BLUETOOTH_DATA_TYPE_COMPLETE_LIST_OF_128_BIT_SERVICE_CLASS_UUIDS,
    0x9E, 0xCA, 0xDC, 0x24, 0x0E, 0xE5, 0xA9, 0xE0, 0x93, 0xF3, 0xA3, 0xB5, 0x01, 0x00, 0x40, 0x6E,
};

constexpr int MAX_LINES = 8;
constexpr int LINE_LEN = 64;

hci_con_handle_t conHandle = HCI_CON_HANDLE_INVALID;
bool notifyEnabled = false;
btstack_packet_callback_registration_t hciCallback;

char txBuf[2048];          
size_t txLen = 0;
char rxLine[LINE_LEN];    
size_t rxLen = 0;
char lines[MAX_LINES][LINE_LEN];   
int lineHead = 0;
int lineCount = 0;

void pushLine() {
    if (rxLen == 0) return;
    rxLine[rxLen] = '\0';
    if (lineCount < MAX_LINES) {
        int idx = (lineHead + lineCount) % MAX_LINES;
        strcpy(lines[idx], rxLine);
        ++lineCount;
    }
    rxLen = 0;
}


void sendChunk() {
    if (conHandle == HCI_CON_HANDLE_INVALID || !notifyEnabled || txLen == 0) return;
    uint16_t mtu = att_server_get_mtu(conHandle);
    size_t maxChunk = mtu > 3 ? mtu - 3 : 20;
    size_t chunk = txLen < maxChunk ? txLen : maxChunk;
    att_server_notify(conHandle, TX_HANDLE, reinterpret_cast<const uint8_t*>(txBuf), static_cast<uint16_t>(chunk));
    memmove(txBuf, txBuf + chunk, txLen - chunk);
    txLen -= chunk;
    if (txLen > 0) att_server_request_can_send_now_event(conHandle);
}

uint16_t attRead(hci_con_handle_t, uint16_t, uint16_t, uint8_t*, uint16_t) {
    return 0;
}

int attWrite(hci_con_handle_t con, uint16_t handle, uint16_t mode, uint16_t, uint8_t* buffer, uint16_t size) {
    if (mode != ATT_TRANSACTION_MODE_NONE) return 0;

   
    if (handle == TX_CCC_HANDLE) {
        conHandle = con;
        notifyEnabled = little_endian_read_16(buffer, 0) == GATT_CLIENT_CHARACTERISTICS_CONFIGURATION_NOTIFICATION;
        printf("[BLE] notifications %s\n", notifyEnabled ? "on" : "off");
        if (notifyEnabled) send("RoboArm ready. Type help\n");
        return 0;
    }

    
    if (handle == RX_HANDLE) {
        for (uint16_t i = 0; i < size; ++i) {
            char c = static_cast<char>(buffer[i]);
            if (c == '\n' || c == '\r')
                pushLine();
            else if (rxLen < LINE_LEN - 1)
                rxLine[rxLen++] = c;
        }
        pushLine();   
    }
    return 0;
}

void packetHandler(uint8_t type, uint16_t, uint8_t* packet, uint16_t) {
    if (type != HCI_EVENT_PACKET) return;
    switch (hci_event_packet_get_type(packet)) {
        case BTSTACK_EVENT_STATE:
            if (btstack_event_state_get_state(packet) == HCI_STATE_WORKING) {
                bd_addr_t addr;
                gap_local_bd_addr(addr);
                printf("[BLE] ready, advertising as RoboArm (%s)\n", bd_addr_to_str(addr));
            }
            break;
        case ATT_EVENT_CONNECTED:
            conHandle = att_event_connected_get_handle(packet);
            printf("[BLE] phone connected\n");
            break;
        case ATT_EVENT_DISCONNECTED:
            conHandle = HCI_CON_HANDLE_INVALID;
            notifyEnabled = false;
            txLen = 0;
            rxLen = 0;
            printf("[BLE] phone disconnected\n");
            break;
        case ATT_EVENT_CAN_SEND_NOW:
            sendChunk();
            break;
        default:
            break;
    }
}

}  

void init() {
    l2cap_init();
    sm_init();
    att_server_init(profile_data, attRead, attWrite);

    hciCallback.callback = &packetHandler;
    hci_add_event_handler(&hciCallback);
    att_server_register_packet_handler(packetHandler);

   
    bd_addr_t nullAddr = {0};
    gap_advertisements_set_params(160, 160, 0, 0, nullAddr, 0x07, 0x00);
    gap_advertisements_set_data(sizeof(ADV_DATA), const_cast<uint8_t*>(ADV_DATA));
    gap_advertisements_enable(1);

    hci_power_control(HCI_POWER_ON);
}

bool isConnected() {
    return conHandle != HCI_CON_HANDLE_INVALID && notifyEnabled;
}

void send(const char* text) {
    if (!isConnected()) return;
    size_t n = strlen(text);
    size_t space = sizeof(txBuf) - txLen;
    if (n > space) n = space;
    memcpy(txBuf + txLen, text, n);
    txLen += n;
    att_server_request_can_send_now_event(conHandle);
}

bool readLine(char* out, size_t maxLen) {
    if (lineCount == 0) return false;
    strncpy(out, lines[lineHead], maxLen - 1);
    out[maxLen - 1] = '\0';
    lineHead = (lineHead + 1) % MAX_LINES;
    --lineCount;
    return true;
}

}  
