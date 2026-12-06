#include <cstdio>
#include <cstring>
#include <cstdlib>
#include <cctype>
#include <cstdarg>
#include <cmath>
#include "pico/stdlib.h"
#include "pico/stdio_usb.h"
#include "pico/cyw43_arch.h"
#include "hardware/i2c.h"
#include "pca9685.h"
#include "ble_uart.h"

constexpr uint SDA_PIN = 4;
constexpr uint SCL_PIN = 5;
constexpr uint8_t PCA_ADDR = 0x42;
constexpr uint32_t TICK_MS = 10;
constexpr int GRIPPER = 3;
constexpr int GRIPPER_OPEN = 15;
constexpr int GRIPPER_CLOSED = 118;

struct Joint {
    const char* name;
    uint8_t channel;
    int minAngle;
    int maxAngle;
    int homeAngle;
    bool on;
    float pos;
    float vel;
    int target;
};

Joint joints[] = {
    {"base",    0, 10, 170, 100, false, 0, 0, 0},
    {"left",    1, 10, 110,  60, false, 0, 0, 0},
    {"right",   2, 10,  80,  70, false, 0, 0, 0},
    {"gripper", 3, 15, 118,  65, false, 0, 0, 0},
};
constexpr int JOINT_COUNT = sizeof(joints) / sizeof(joints[0]);

PCA9685 pca(i2c0, PCA_ADDR);
Servo servos[JOINT_COUNT] = {Servo(pca, 0), Servo(pca, 1), Servo(pca, 2), Servo(pca, 3)};

int stepDelayMs = 20;

static void led(bool on) {
    cyw43_arch_gpio_put(CYW43_WL_GPIO_LED_PIN, on);
}

static void out(const char* fmt, ...) {
    char buf[256];
    va_list args;
    va_start(args, fmt);
    vsnprintf(buf, sizeof(buf), fmt, args);
    va_end(args);
    fputs(buf, stdout);
    ble_uart::send(buf);
}

static bool parseInt(const char* s, int& value) {
    if (!s || !*s) return false;
    char* end = nullptr;
    long v = strtol(s, &end, 10);
    if (*end != '\0') return false;
    value = static_cast<int>(v);
    return true;
}

static void printHelp() {
    out("Commands:\n");
    out("  help                 - this list\n");
    out("  status               - positions of all servos\n");
    out("  servo <1-4> <angle>  - move servo smoothly, e.g. servo 1 45\n");
    out("  home                 - rest pose: base 100, left 60, right 70, gripper 60\n");
    out("  open / close         - open / close the gripper\n");
    out("  off <1-4|all>        - release servo (no signal)\n");
    out("  speed <5-100>        - ms per degree (bigger = slower)\n");
}

static void printStatus() {
    for (int i = 0; i < JOINT_COUNT; ++i) {
        const Joint& j = joints[i];
        if (!j.on)
            out("  %d %-8s off       limits %d..%d\n", i + 1, j.name, j.minAngle, j.maxAngle);
        else
            out("  %d %-8s %3d -> %3d limits %d..%d\n", i + 1, j.name,
                static_cast<int>(lroundf(j.pos)), j.target, j.minAngle, j.maxAngle);
    }
    out("  speed: %d ms/deg\n", stepDelayMs);
}

static void moveJoint(int index, int angle) {
    Joint& j = joints[index];
    if (angle < j.minAngle || angle > j.maxAngle) {
        out("ERR servo %d: angle %d outside limits %d..%d\n", index + 1, angle, j.minAngle, j.maxAngle);
        return;
    }
    j.target = angle;
    if (!j.on) {
        j.on = true;
        j.pos = static_cast<float>(angle);
        j.vel = 0;
        servos[index].write(j.pos);
    }
    out("OK servo %d %d\n", index + 1, angle);
}

static void releaseJoint(int index) {
    pca.off(joints[index].channel);
    joints[index].on = false;
    joints[index].vel = 0;
}

static void handleLine(char* line) {
    char* cmd = strtok(line, " \t");
    if (!cmd) return;
    char* a1 = strtok(nullptr, " \t");
    char* a2 = strtok(nullptr, " \t");

    if (!strcmp(cmd, "help")) {
        printHelp();
    } else if (!strcmp(cmd, "status")) {
        printStatus();
    } else if (!strcmp(cmd, "servo")) {
        int n, angle;
        if (!parseInt(a1, n) || !parseInt(a2, angle) || n < 1 || n > JOINT_COUNT) {
            out("ERR usage: servo <1-%d> <angle>\n", JOINT_COUNT);
            return;
        }
        moveJoint(n - 1, angle);
    } else if (!strcmp(cmd, "home")) {
        for (int i = 0; i < JOINT_COUNT; ++i) {
            bool wasOff = !joints[i].on;
            moveJoint(i, joints[i].homeAngle);
            if (wasOff) sleep_ms(500);
        }
    } else if (!strcmp(cmd, "open")) {
        moveJoint(GRIPPER, GRIPPER_OPEN);
    } else if (!strcmp(cmd, "close")) {
        moveJoint(GRIPPER, GRIPPER_CLOSED);
    } else if (!strcmp(cmd, "off")) {
        int n;
        if (a1 && !strcmp(a1, "all")) {
            for (int i = 0; i < JOINT_COUNT; ++i) releaseJoint(i);
            out("OK all servos off\n");
        } else if (parseInt(a1, n) && n >= 1 && n <= JOINT_COUNT) {
            releaseJoint(n - 1);
            out("OK servo %d off\n", n);
        } else {
            out("ERR usage: off <1-%d|all>\n", JOINT_COUNT);
        }
    } else if (!strcmp(cmd, "speed")) {
        int ms;
        if (!parseInt(a1, ms) || ms < 5 || ms > 100) {
            out("ERR usage: speed <5-100>\n");
            return;
        }
        stepDelayMs = ms;
        out("OK speed %d\n", ms);
    } else {
        out("ERR unknown command '%s' (type help)\n", cmd);
    }
}

static void pollSerial() {
    static char buf[64];
    static int len = 0;
    int c;
    while ((c = getchar_timeout_us(0)) != PICO_ERROR_TIMEOUT) {
        if (c == '\r' || c == '\n') {
            if (len > 0) {
                buf[len] = '\0';
                printf("> %s\n", buf);
                handleLine(buf);
                len = 0;
            }
        } else if (len < static_cast<int>(sizeof(buf)) - 1) {
            buf[len++] = static_cast<char>(tolower(c));
        }
    }
}

static bool stepJoint(Joint& j) {
    float diff = j.target - j.pos;
    if (fabsf(diff) < 0.05f && fabsf(j.vel) < 0.01f) {
        j.pos = static_cast<float>(j.target);
        j.vel = 0;
        return false;
    }

    float maxSpeed = static_cast<float>(TICK_MS) / stepDelayMs;
    float accel = maxSpeed / 20.0f;

    float brakeSpeed = sqrtf(2.0f * accel * fabsf(diff));
    float wanted = fminf(maxSpeed, brakeSpeed);
    if (diff < 0) wanted = -wanted;

    if (j.vel < wanted) j.vel = fminf(j.vel + accel, wanted);
    else j.vel = fmaxf(j.vel - accel, wanted);

    float next = j.pos + j.vel;
    if ((diff > 0 && next >= j.target) || (diff < 0 && next <= j.target)) {
        next = static_cast<float>(j.target);
        j.vel = 0;
    }
    j.pos = next;
    return true;
}

static void updateMotion() {
    static uint32_t last = 0;
    uint32_t now = to_ms_since_boot(get_absolute_time());
    if (now - last < TICK_MS) return;
    last = now;

    bool moving = false;
    for (int i = 0; i < JOINT_COUNT; ++i) {
        Joint& j = joints[i];
        if (!j.on) continue;
        if (stepJoint(j)) {
            servos[i].write(j.pos);
            moving = true;
        }
    }
    led(moving);
}

int main() {
    stdio_init_all();
    if (cyw43_arch_init()) {
        while (true) {
            printf("ERROR: cyw43 init failed\n");
            sleep_ms(1000);
        }
    }

    for (int i = 0; i < 3; ++i) {
        led(true);
        sleep_ms(150);
        led(false);
        sleep_ms(150);
    }
    for (int i = 0; i < 30 && !stdio_usb_connected(); ++i)
        sleep_ms(100);

    i2c_init(i2c0, 100 * 1000);
    gpio_set_function(SDA_PIN, GPIO_FUNC_I2C);
    gpio_set_function(SCL_PIN, GPIO_FUNC_I2C);
    gpio_pull_up(SDA_PIN);
    gpio_pull_up(SCL_PIN);

    while (!pca.begin(50.0f)) {
        printf("ERROR: PCA9685 not found at 0x%02X\n", PCA_ADDR);
        led(true);
        sleep_ms(100);
        led(false);
        sleep_ms(900);
    }
    for (int i = 0; i < JOINT_COUNT; ++i)
        pca.off(joints[i].channel);

    printf("\n=== RoboArm ===\n");
    printf("All servos are off. Type 'home' to start.\n");
    printHelp();

    ble_uart::init();

    while (true) {
        cyw43_arch_poll();
        pollSerial();

        char line[64];
        while (ble_uart::readLine(line, sizeof(line))) {
            for (char* p = line; *p; ++p) *p = static_cast<char>(tolower(*p));
            printf("[BLE] > %s\n", line);
            handleLine(line);
        }

        updateMotion();
        sleep_ms(1);
    }
}
