#include "CSVRead.h"
#include "FileSet.h"

int CSVRead() {
	if(access(FILENAME, F_OK) != 0) {
        printf("\033[31m文件不存在: %s\033[0m\n", FILENAME);
        return 1;
    }
    // 打开文件
    FILE *file = fopen(FILENAME, "r");
    if(file == NULL) {
        printf("\033[33mCSVRead 打开文件 文件打开失败\033[0m\n");
        return 1;
    }

    // 初始化二维数组指针为 NULL
    for(int i = 0; i < MAX_ROWS; i++) {
        for(int j = 0; j < MAX_CLOS; j++) {
            CSVData[i][j] = NULL;
        }
    }

    // 逐行读取文件相关变量
    char CSV_Line_Buffer[4096];
    char *CSV_Divid_Part;
    int i = 0;  // 行计数器
    // long Line_Char_Num = 0; // 如果不需要可以移除

    // 逐行读取文件
    while(fgets(CSV_Line_Buffer, sizeof(CSV_Line_Buffer), file) != NULL && i < MAX_ROWS) {
        // 移除换行符和回车符（Windows换行符是\r\n）
        CSV_Line_Buffer[strcspn(CSV_Line_Buffer, "\n")] = '\0';
        CSV_Line_Buffer[strcspn(CSV_Line_Buffer, "\r")] = '\0';
        
        // 拆分第一列数据
        CSV_Divid_Part = strtok(CSV_Line_Buffer, ",");
        int j = 0;  // 每行都从第0列开始
        
        // 写入每行数据
        while(CSV_Divid_Part != NULL && j < MAX_CLOS) {
            // 分配内存
            CSVData[i][j] = malloc(strlen(CSV_Divid_Part) + 1);
            if(CSVData[i][j] != NULL) {
                strcpy(CSVData[i][j], CSV_Divid_Part);
            } else {
                printf("\033[33m第%d 行 %d 列数据分配内存失败\033[0m\n", i, j);
            }
            
            // 拆分下一列
            CSV_Divid_Part = strtok(NULL, ",");
            j++;
        }
        
        i++; // 行计数+1
    }

    // 关闭文件
    if(fclose(file) != 0) {
        printf("\033[33mCSVRead 关闭文件 文件关闭失败\033[0m\n");
        return 1;
    }
    
    return 0;
}