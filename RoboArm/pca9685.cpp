#include "pca9685.h"
#include "pico/stdlib.h"

namespace {
constexpr uint8_t REG_MODE1 = 0x00;
constexpr uint8_t REG_PRESCALE = 0xFE;
constexpr uint8_t REG_LED0_ON_L = 0x06;
constexpr float OSC_HZ = 25000000.0f;
constexpr uint TIMEOUT_US = 10000;
}

PCA9685::PCA9685(i2c_inst_t* i2c, uint8_t address) : i2c_(i2c), addr_(address) {}

bool PCA9685::writeReg(uint8_t reg, uint8_t value) {
    uint8_t buf[2] = {reg, value};
    return i2c_write_timeout_us(i2c_, addr_, buf, 2, false, TIMEOUT_US) == 2;
}

bool PCA9685::readReg(uint8_t reg, uint8_t& value) {
    if (i2c_write_timeout_us(i2c_, addr_, &reg, 1, true, TIMEOUT_US) != 1) return false;
    return i2c_read_timeout_us(i2c_, addr_, &value, 1, false, TIMEOUT_US) == 1;
}

bool PCA9685::begin(float freqHz) {
    freq_ = freqHz;
    if (!writeReg(REG_MODE1, 0x00)) return false;
    sleep_ms(1);

    uint8_t prescale = static_cast<uint8_t>(OSC_HZ / (4096.0f * freqHz) + 0.5f) - 1;
    uint8_t old = 0;
    if (!readReg(REG_MODE1, old)) return false;
    writeReg(REG_MODE1, (old & 0x7F) | 0x10);
    writeReg(REG_PRESCALE, prescale);
    writeReg(REG_MODE1, old);
    sleep_ms(5);
    return writeReg(REG_MODE1, old | 0xA0);
}

void PCA9685::setPWM(uint8_t channel, uint16_t on, uint16_t off) {
    uint8_t buf[5] = {
        static_cast<uint8_t>(REG_LED0_ON_L + 4 * channel),
        static_cast<uint8_t>(on & 0xFF), static_cast<uint8_t>(on >> 8),
        static_cast<uint8_t>(off & 0xFF), static_cast<uint8_t>(off >> 8)};
    i2c_write_timeout_us(i2c_, addr_, buf, 5, false, TIMEOUT_US);
}

void PCA9685::setPulseUs(uint8_t channel, float us) {
    float periodUs = 1000000.0f / freq_;
    int ticks = static_cast<int>(us * 4096.0f / periodUs + 0.5f);
    if (ticks < 0) ticks = 0;
    if (ticks > 4095) ticks = 4095;
    setPWM(channel, 0, static_cast<uint16_t>(ticks));
}

void PCA9685::off(uint8_t channel) {
    setPWM(channel, 0, 0);
}

Servo::Servo(PCA9685& pca, uint8_t channel, uint16_t minUs, uint16_t maxUs)
    : pca_(pca), channel_(channel), minUs_(minUs), maxUs_(maxUs) {}

void Servo::write(float angle) {
    if (angle < 0) angle = 0;
    if (angle > 180) angle = 180;
    float us = minUs_ + (maxUs_ - minUs_) * angle / 180.0f;
    pca_.setPulseUs(channel_, us);
}
