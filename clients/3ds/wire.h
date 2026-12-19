#pragma once
#include <mbedtls/chachapoly.h>
#include <mbedtls/sha256.h>
#include <mbedtls/platform_util.h>
#include <string.h>

// Each DX3/1 message has a distinct key. Roles 2 and 4 verify desktop replies.
static int message(unsigned char role,const unsigned char code[16],const unsigned char *binding,
                   unsigned char nonce[12],unsigned char *data,size_t size,unsigned char tag[16]){
    unsigned char input[17]={role},key[32];
    memcpy(input+1,code,16);
    mbedtls_chachapoly_context ctx;
    mbedtls_chachapoly_init(&ctx);
    int err=mbedtls_sha256(input,sizeof input,key,0);
    if(!err) err=mbedtls_chachapoly_setkey(&ctx,key);
    if(!err) err=(role&1)
        ? mbedtls_chachapoly_encrypt_and_tag(&ctx,size,nonce,binding,binding?12:0,data,data,tag)
        : mbedtls_chachapoly_auth_decrypt(&ctx,size,nonce,binding,binding?12:0,tag,data,data);
    mbedtls_chachapoly_free(&ctx);
    mbedtls_platform_zeroize(input,sizeof input);
    mbedtls_platform_zeroize(key,sizeof key);
    return err;
}
