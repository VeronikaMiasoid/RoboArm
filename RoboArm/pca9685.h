#pragma once

#include <cstdint>
#include "hardware/i2c.h"

class PCA9685 {
public:
    PCA9685(i2c_inst_t* i2c, uint8_t address);

    bool begin(float freqHz = 50.0f);
    void setPWM(uint8_t channel, uint16_t on, uint16_t off);
    void setPulseUs(uint8_t channel, float us);
    void off(uint8_t channel);

private:
    bool writeReg(uint8_t reg, uint8_t value);
    bool readReg(uint8_t reg, uint8_t& value);

    i2c_inst_t* i2c_;
    uint8_t addr_;
    float freq_ = 50.0f;
};

class Servo {
public:
    Servo(PCA9685& pca, uint8_t channel, uint16_t minUs = 500, uint16_t maxUs = 2500);

    void write(float angle);

private:
    PCA9685& pca_;
    uint8_t channel_;
    uint16_t minUs_;
    uint16_t maxUs_;
};
